using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    // No sample project, visual objects, leaf object or generated asset files.
    // Entry's own implementation is the integrated declaration anchor.
    void WriteEmptyVisual(string source)
    {
        Directory.CreateDirectory(source);
        Write(source,"project.cproj","""
            project Example.RigAsset version "0.1.0" {
              standalone true;
              entry Example.RigAsset::Entry;
              registry Confectory.Build.DotNet "target/pack.cpack";
              dependency Confectory.Build.DotNet version "0.1.0";
              target linux Confectory.Build.DotNet::Linux;
              target windows Confectory.Build.DotNet::Portable;
              element Entry function "Entry.celem";
              element EntryBody implementation "EntryBody.celem";
              element Main function "Main.celem";
              element MainBody implementation "MainBody.celem";
            }
            """);
        Write(source,"Entry.celem","function Example.RigAsset::Entry () -> int { provide Example.RigAsset::Entry with Example.RigAsset::EntryBody; }");
        Write(source,"EntryBody.celem","implementation Example.RigAsset::EntryBody for Example.RigAsset::Entry () -> int { import Example.RigAsset::Main as Run () -> int; body common \"EntryBody.csbody\"; }");
        Write(source,"EntryBody.csbody","return calls.Run.Invoke();");
        Write(source,"Main.celem","function Example.RigAsset::Main () -> int { provide Example.RigAsset::Main with Example.RigAsset::MainBody; }");
        Write(source,"MainBody.celem","implementation Example.RigAsset::MainBody for Example.RigAsset::Main () -> int { import Confectory.RigMotion::Evaluate as Evaluate (string,string,double,bool) -> string; body common \"MainBody.csbody\"; }");
        Directory.CreateDirectory(Path.Combine(source,"target"));
        foreach(string file in new[]{"pack.cpack","portable.celem","linux.celem"})
            HostTools.WriteFixture(Path.Combine(source,"target",file),File.ReadAllBytes(Path.Combine(tools.Repo,"targets","dotnet",file)));
        foreach(var (folder,ns) in new[]{("rig-motion","RigMotion"),("render-authoring","RenderAuthoring"),
            ("mesh-authoring","MeshAuthoring"),("project-resources","ProjectResources"),("file-stream","FileStream")})
        {
            string dest=Path.Combine(source,"packs",folder);Directory.CreateDirectory(dest);
            foreach(string path in Directory.GetFiles(Path.Combine(tools.Repo,"packs",folder)).Where(path=>Path.GetExtension(path) is ".celem" or ".csbody" or ".cpack"))
                HostTools.WriteFixture(Path.Combine(dest,Path.GetFileName(path)),File.ReadAllBytes(path));
            Append(source,"project.cproj",$"""registry Confectory.{ns} "packs/{folder}/pack.cpack"; dependency Confectory.{ns} version "0.1.0";""");
        }
    }
    static void BindFirstVisual(string source)
    {
        // Imports are resolved in the consuming Entry scope, including
        // transitive imports. Keep its only direct provide the entry itself.
        Append(source,"project.cproj","element Visual module \"Visual.celem\";");
        Append(source,"Entry.celem","module Example.RigAsset::Visual;");
        Write(source,"Visual.celem","module Example.RigAsset::Visual { }");
        foreach(var (fn,args) in new[]{
            ("RigMotion::Evaluate","string,string,double,bool"),("RigMotion::Command","string,string,string"),
            ("RigMotion::Validate","string"),("RenderAuthoring::Command","string,string,string"),
            ("BoneVariant::ResolveBind","string,string,string"),("MeshBinding::BindLayer","string,string,string,string,string,string,string")})
            Append(source,"Visual.celem",$"require Confectory.{fn} ({args}) -> string; default Confectory.{fn} with Confectory.{fn}Body;");
    }
    // Same namespace, IDs, version and pack providers, two distinct project
    // stores. Only the session holding the exact registration plan can use it.
    public async Task PartIsolation()
    {
        string cfg=Path.Combine(tools.Root,"isolated-parts.json");
        var projects=new List<object>();
        var dirs=new List<string>();
        foreach(string id in new[]{"first","second"}){
            string root=Path.Combine(tools.Root,"captured-"+id),store=root+"-store";
            WriteMeshFixture(root);
            Append(root,"project.cproj","element Anchor object \"Anchor.celem\"; always Example.RigAsset::Anchor;");
            Write(root,"Anchor.celem","object Example.RigAsset::Anchor { }");
            var(approval,_)=await tools.Inspect(root,store);
            projects.Add(new{id,label="Rig",root,store,projectFile=Path.Combine(root,"project.cproj"),approval});
            dirs.Add(root);
        }
        var originals=dirs.Select(x=>Snapshot(x)).ToArray();
        File.WriteAllText(cfg,J(new{projects}));
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string In(string id,string expr)=>Q("iframe[data-project="+id+"]")+".contentWindow.eval("+J(expr)+")";
        const string plan="call('/api/rig/part-plan?source=Example.RigAsset::Rig',{})";
        await using(var host=await StartHome(cfg)){
            await using var page=await browser.NewPage(host.Url);
            await page.Fill(Q("#home-token"),host.Token);await page.Click(Q("#home-connect"));
            await page.Wait("!"+Q("#catalog")+".hidden");
            await page.Click(Q("[data-open-project=first]"));await page.Wait("editors.get('first')?.ready");
            var one=(await page.Eval(In("first",plan)))!;
            await page.Click(Q("#home-button"));await page.Click(Q("#project-list [data-open-project=second]"));await page.Wait("editors.get('second')?.ready");
            var two=(await page.Eval(In("second",plan)))!;
            That(one["source"].S()==two["source"].S()&&one["render"].S()==two["render"].S()&&
                one["part"].S()!=two["part"].S()&&one["revision"].I()==two["revision"].I(),"Isolation fixture");
            string Submit(JsonNode request)=>In("second","call('/api/rig/part-register',"+request.ToJsonString()+").then(()=>0,e=>e.status)");
            That((await page.Eval(Submit(one)))!.GetValue<int>()==409,"Cross-project plan replayed");
            await page.Eval(In("second","call('/api/rig/part-cancel',"+two.ToJsonString()+").then(()=>true)"));
            That((await page.Eval(Submit(two)))!.GetValue<int>()==409,"Cancelled plan replayed");
            That(dirs.All(d=>Frames(d+"-store").Count==0),"Request wrote a journal frame");
            string F(string css)=>In("second",Q(css));
            if((await page.Eval(F("#finder")+".hidden"))!.GetValue<bool>())await page.Click(F("#finder-toggle"));
            await page.Click(F("#finder-areas [data-area=visual]"));await page.Fill(F("#visual-kind"),"Mesh");
            await page.Click(F("[data-create-part='Example.RigAsset::Rig']"));await page.Wait(F("dialog[data-part-create]"));
            string id=(await page.Eval(F("dialog[data-part-create]")+".dataset.partCreate")).S();
            await page.Click(F("[data-part=part-register]"));
            string field=Page.State(id,"document");
            await page.Wait(In("second",field+"?.rigEditor"));
            That((await page.Eval(In("second","JSON.parse("+field+".saved.value).rig"))).S()=="Crane"&&
                Frames(dirs[0]+"-store").Count==0&&Frames(dirs[1]+"-store").Count==1,"Captured Rig or wrong store");
            Console.WriteLine("Late two Home projects with identical Rig IDs, foreign and cancelled plans refused, only second captured Crane received Part");
        }
        for(int i=0;i<dirs.Count;i++)Same(dirs[i],originals[i]);
        pass("Part registration isolated across identical direct Rig declarations");
    }
    public Task RootRig()=>RootRig(false);
    public Task FirstRig()=>RootRig(true);
    public Task LatePart()=>RootRig(true,true);
    async Task RootRig(bool first,bool late=false,bool glb=false,bool skin=false,bool fbx=false,bool play=false)
    {
        const string id="Example.RigAsset::Parts",rig="Example.RigAsset::Rig",editor="editors.get('assembly')";
        string source=Path.Combine(tools.Root,glb?"glb-rig":fbx?"fbx-rig":late?"late-part":first?"first-rig":"root-rig"),store=source+"-store",config=source+"-home.json";
        string modelFile=Path.Combine(tools.Root,"twins.glb");
        string? character=fbx&&skin?Environment.GetEnvironmentVariable("CONFECTORY_TEST_FBX_SKIN"):null;
        bool full=character!=null;
        byte[]? originalFbx=null;
        string? reference=skin&&!fbx?Environment.GetEnvironmentVariable("CONFECTORY_RIGGED_SIMPLE"):null;
        bool real=reference!=null;
        bool rich=skin&&!fbx&&!real&&Environment.GetEnvironmentVariable("CONFECTORY_GLB_PRIMITIVES")=="1";
        string glbKind=rich?"skin-rich":skin?"skin":"valid",tip=real?"Joint4":"Joint2";
        if(real){
            modelFile=reference!;
            File.WriteAllText(Path.Combine(tools.Root,"RiggedSimple-NOTICE.txt"),
                "Rigged Simple © 2017 Cesium. CC BY 4.0 https://creativecommons.org/licenses/by/4.0/ Original GLB unchanged. Preview images use a new bend and simplified shading. https://github.com/KhronosGroup/glTF-Sample-Assets/blob/main/Models/RiggedSimple/README.md");
            That(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(modelFile)))==
                "3a79dabb67bb0cd598a18d08b954d9d357c27c30672f82ef5d3f4e7fe6ca3401","Expected unchanged Khronos Rigged Simple");
            Console.WriteLine("GLB Rigged Simple © 2017 Cesium, CC BY 4.0 https://creativecommons.org/licenses/by/4.0/ unchanged");
        }else if(skin&&fbx){
            modelFile=character??Path.Combine(tools.Root,"bound.fbx");
            if(!full)File.WriteAllBytes(modelFile,FbxBytes(skin:true));
            originalFbx=File.ReadAllBytes(modelFile);
        }else if(glb)File.WriteAllBytes(modelFile,GlbBytes(glbKind));
        if(first)WriteEmptyVisual(source);else WriteMeshFixture(source);
        foreach(var (folder,ns) in new[]{("bone-variant","BoneVariant"),("mesh-binding","MeshBinding")})
        {
            string dest=Path.Combine(source,"packs",folder);Directory.CreateDirectory(dest);
            foreach(string path in Directory.GetFiles(Path.Combine(tools.Repo,"packs",folder)).Where(path=>Path.GetExtension(path) is ".celem" or ".csbody" or ".cpack"))
                HostTools.WriteFixture(Path.Combine(dest,Path.GetFileName(path)),File.ReadAllBytes(path));
            Append(source,"project.cproj",$"""registry Confectory.{ns} "packs/{folder}/pack.cpack"; dependency Confectory.{ns} version "0.1.0";""");
        }
        string? capturedMesh=glb?Environment.GetEnvironmentVariable(skin?"CONFECTORY_TEST_V2_MESH":"CONFECTORY_TEST_V1_MESH"):null;
        if(capturedMesh!=null){
            foreach(string name in new[]{"Plan.csbody","Assemble.csbody","PartSchema.celem"})
                File.Copy(Path.Combine(capturedMesh,name),Path.Combine(source,"packs","mesh-authoring",name),true);
            Console.WriteLine(skin?"GLB previous exact v2 provider":"GLB previous exact Mesh v1 provider loaded for rigid regression");
        }
        if(first)BindFirstVisual(source);
        else Append(source,"Main.celem","use object Example.RigAsset::Parts; provide Confectory.BoneVariant::ResolveBind with Confectory.BoneVariant::ResolveBindBody; provide Confectory.MeshBinding::BindLayer with Confectory.MeshBinding::BindLayerBody;");
        Append(source,"MainBody.celem","import Confectory.MeshBinding::BindLayer as BindLayer (string,string,string,string,string,string,string) -> string;");
        if(!first){
            Append(source,"project.cproj","""element Anchor object "Anchor.celem"; always Example.RigAsset::Anchor;""");
            Write(source,"Anchor.celem","object Example.RigAsset::Anchor { }");
            Append(source,"project.cproj","element Parts object \"Parts.celem\"; always Example.RigAsset::Parts;");
            Write(source,"Parts.celem","object "+id+" extends Confectory.MeshAuthoring::PartDocument { value document = "+
                J(J(new{schemaVersion=1,rig="Crane",parts=Array.Empty<string>()}))+"; }");
        }
        Append(source,"MainBody.celem","import Confectory.RenderAuthoring::Command as Render (string,string,string) -> string; import Confectory.MeshAuthoring::Assemble as Assemble (string,string,string) -> string; import Confectory.ProjectResources::Runtime as Resource (string,string,string) -> string;");
        Write(source,"MainBody.csbody","""
            using var catalog=System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllBytes(System.IO.Path.Combine(AppContext.BaseDirectory,"public-linkage.json")));
            string Read(string id)=>System.Linq.Enumerable.Single(catalog.RootElement.GetProperty("elements").EnumerateArray(),e=>e.GetProperty("id").GetString()==id).GetProperty("metadataValues").GetProperty("document").GetProperty("value").GetString()!;
            string partDocument=System.Linq.Enumerable.Single(System.Linq.Enumerable.Select(catalog.RootElement.GetProperty("elements").EnumerateArray(),e=>e.GetProperty("id").GetString()!),x=>x.StartsWith("Example.RigAsset::P",StringComparison.Ordinal)&&x.Length=="Example.RigAsset::P".Length+24);
            string doc=Read(partDocument);
            string owner="Example.RigAsset::"+System.Text.Json.Nodes.JsonNode.Parse(doc)!["rig"]!.ToString();
            string key=owner.Substring(owner.Length-24);
            var files=new System.Collections.Generic.Dictionary<string,string>();
            System.Text.Json.Nodes.JsonNode R(string owner,string action,object payload)=>System.Text.Json.Nodes.JsonNode.Parse(calls.Resource.Invoke(owner,action,System.Text.Json.JsonSerializer.Serialize(payload)))!;
            string instance=R("","open",new{})["owner"]!.ToString();
            try{
                var skin=System.Text.Json.Nodes.JsonNode.Parse(doc)!["skin"];
                if(skin!=null){
                    string id=skin["id"]!.ToString();
                    string handle=R(instance,"load",new{id,hash=skin["hash"]!.ToString(),kind="mesh"})["handle"]!.ToString();
                    try{files.Add(id,R(instance,"read",new{handle})["data"]!.ToString());}
                    finally{R(instance,"release",new{handle});}
                }
                foreach(var part in System.Text.Json.Nodes.JsonNode.Parse(doc)!["parts"]!.AsArray())
                foreach(var entry in part!["layers"]!.AsArray()){
                    var row=entry!["mesh"]!;
                    string id=row["id"]!.ToString();
                    if(files.ContainsKey(id))continue;
                    string handle=R(instance,"load",new{id,hash=row["hash"]!.ToString(),kind="mesh"})["handle"]!.ToString();
                    try{files.Add(id,System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(R(instance,"read",new{handle})["data"]!.ToString())));}
                    finally{R(instance,"release",new{handle});}
                }
                string filesJson=System.Text.Json.JsonSerializer.Serialize(files);
                if(skin==null){
                var layer=System.Text.Json.Nodes.JsonNode.Parse(doc)!["parts"]![0]!["layers"]![0]!;
                string variant=layer["targetBone"]!.ToString();
                Console.WriteLine("BOUND "+calls.BindLayer.Invoke(owner,Read(owner),variant,Read(variant),doc,layer["id"]!.ToString(),filesJson));
                }
                foreach(int i in new[]{0,1,2}){
                    string pose=calls.Evaluate.Invoke(Read(owner),"Open",.5*i,false);
                    var timeline=System.Text.Json.Nodes.JsonNode.Parse(Read(owner))!["actions"]![0]!;
                    double end=0;int index=0;
                    foreach(var delta in timeline["deltas"]!.AsArray()){
                        end+=delta!["duration"]!.GetValue<double>();
                        if(.5*i<end)break;
                        index++;
                    }
                    var keyPose=timeline["keyPoses"]![index]!["id"]!.ToString();
                    string geometry=calls.Assemble.Invoke(doc,pose,filesJson);
                    if(geometry.Length>65536){
                        using var data=System.Text.Json.JsonDocument.Parse(geometry);
                        var coordinates=System.Text.Json.JsonSerializer.Deserialize<double[][]>(data.RootElement.GetProperty("vertices"))!;
                        var faces=System.Text.Json.JsonSerializer.Deserialize<int[][]>(data.RootElement.GetProperty("triangles"))!;
                        var normalized=System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new{coordinates,faces});
                        geometry=System.Text.Json.JsonSerializer.Serialize(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(normalized)));
                    }
                    Console.WriteLine("KEY"+i+" "+geometry);
                    Console.WriteLine("FRAME"+i+" "+calls.Render.Invoke("picture",Read("Example.RigAsset::D"+key),
                        System.Text.Json.JsonSerializer.Serialize(new{action="Open",time=.5*i,loop=false,keyPose})));
                }
            }finally{R(instance,"close",new{});}
            return 0;
            """);
        if(first){
            That(!File.ReadAllText(Path.Combine(source,"project.cproj")).Contains(" object ")&&
                !new[]{"Rig","Render","Parts","Anchor"}.Any(x=>File.Exists(Path.Combine(source,x+".celem"))),"Fixture contains a baseline object");
            Console.WriteLine("First Entry and Main with provider module, zero object declarations");
        }
        if(play)LinkMeshView(source,full);
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string collaborationOwnerHash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        string instances=source+"-instances";
        File.WriteAllText(config,J(new{mcpInstances=fbx?instances:null,projects=new[]{new{id="assembly",label="Bind",root=source,store=store+"-viewer",projectFile=Path.Combine(source,"project.cproj"),approval=digest,collaborationOwnerHash}}}));
        string fileName=Path.Combine(tools.Root,"shared.obj");
        byte[] originalBytes=System.Text.Encoding.UTF8.GetBytes("\uFEFFv 0 0 0\nv .5 0 0\nv 0 .5 0\nv 0 0 .5\nf 1 2 3\nf 1 3 4\nf 2 3 4\nf 1 4 2\n");
        File.WriteAllBytes(fileName,originalBytes);
        string Inside(string expr)=>"document.querySelector('iframe[data-project=assembly]').contentWindow.eval("+J(expr)+")";
        string bone=first?Page.State("Example.RigAsset::EntryBody","body:common"):Page.State(rig,"document");
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string F(string css)=>Inside(Q(css));
        string C(string key)=>F("[data-part=parts-"+key+"]");
        string K(string key)=>F("[data-part="+key+"]");
        string obj="",png="",blue="",created="",render="",parts="",variant="",saved="",linked="",layer="";
        // A shared host has no local Include Resources command. Exercise that
        // permission model first, then launch the owner's isolated Run host.
        string local=source+"-local.json";
        string? runtimeExportRoot=play?Directory.CreateDirectory(Path.Combine(tools.Evidence,"mesh-distribution")).FullName:null;
        File.WriteAllText(local,J(new{projects=new[]{new{id="assembly",label="Bind",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval=digest,frameRuntime=play,runtimeExportRoot}}}));
        string V(string key)=>F("dialog[data-rig-variant][open] [data-part="+key+"]");
        await using(var host=await StartHome(config,environment:fbx?McpEnvironment():null)){
            await host.ParticipantReply("owner assembly "+secret,true);
            if(fbx)await CheckFbxMcp(host,instances);
            var invite=await host.ParticipantReply("invite assembly Reader viewer",true);
            await using(var peer=await browser.NewPage(host.Url+"project/assembly/")){
                await peer.Fill(Q("#token"),invite["invitation"].S());await peer.Click(Q("#join"));await peer.Wait("connected");
                That((await peer.Eval("call('/api/rig/root-plan',{}).then(()=>0,e=>e.status)"))!.GetValue<int>()==403,"Viewer could create");
                That((await peer.Eval("call('/api/rig/root-save',{}).then(()=>0,e=>e.status)"))!.GetValue<int>()==403,"Viewer could register");
                if(fbx)That(await Api(peer,"/project/assembly/api/rig/model-bones?token="+Guid.NewGuid())==403,"Viewer inspected models");
                if(late)That((await peer.Eval("call('/api/rig/part-plan?source=Example.RigAsset::Rig',{}).then(()=>0,e=>e.status)"))!.GetValue<int>()==403,"Viewer could request Part");
                if(skin)That(await Api(peer,"/project/assembly/api/rig/skin-check",new{part=id,rig,partVersion=1,rigVersion=1,id="none",hash="none"})==403,"Viewer inspected skin");
                That(await Api(peer,"/project/assembly/api/rig/mesh-choices?source=Example.RigAsset::Rig")==403,"Viewer inspected assets");
                That(await Api(peer,"/project/assembly/api/rig/preview",new{id=rig,action="Open",time=.5,plane="front",loop=false,
                    motionMesh=new{layer="Layer",partVersion=0,targetBone=rig,rigVersion=0}})==(first?404:403),"Expected absent Rig or denied layer");
            }
            Console.WriteLine(first?"First viewer refused creation and Mesh, nonexistent Rig returned 404":"Viewer refused Mesh access in a separate collaboration store");
        }
        if(first){
            // Host may inspect a different provider. The native editor must
            // still refuse it, even when its function signatures are identical.
            string other=source+"-changed",otherStore=other+"-store",otherConfig=other+"-home.json";
            WriteEmptyVisual(other);
            Write(other,"MainBody.csbody","return 0;");
            string command="packs/rig-motion/Command.csbody";
            Write(other,command,File.ReadAllText(Path.Combine(other,command))+"\n// fixture-only modified provider");
            var(otherDigest,_)=await tools.Inspect(other,otherStore);
            File.WriteAllText(otherConfig,J(new{projects=new[]{new{id="assembly",label="Changed",root=other,store=otherStore,projectFile=Path.Combine(other,"project.cproj"),approval=otherDigest}}}));
            await using var denied=await StartHome(otherConfig);
            await using var deniedPage=await browser.NewPage(denied.Url);
            await deniedPage.Fill(Q("#home-token"),denied.Token);await deniedPage.Click(Q("#home-connect"));
            await deniedPage.Wait("!"+Q("#catalog")+".hidden");await deniedPage.Click(Q("[data-open-project=assembly]"));
            await deniedPage.Wait(editor+"?.ready");
            That((await deniedPage.Eval(Inside("call('/api/rig/root-plan',{}).then(()=>0,e=>e.status)")))!.GetValue<int>()==403,"Non-native pack admitted");
            Console.WriteLine("First modified RigMotion pack rejected before creation");
        }
        if(fbx&&Environment.GetEnvironmentVariable("CONFECTORY_LEGACY_RIG") is {} oldFolder){
            string old=source+"-legacy",oldStore=old+"-store",oldConfig=old+"-home.json";
            WriteEmptyVisual(old);Write(old,"MainBody.csbody","return 0;");
            foreach(string body in new[]{"rig-motion/Command","mesh-authoring/Assemble","mesh-authoring/Attach","mesh-authoring/Plan"}){
                var path="packs/"+body+".csbody";
                File.Copy(Path.Combine(oldFolder,path),Path.Combine(old,path),true);
            }
            var(oldDigest,_)=await tools.Inspect(old,oldStore);
            File.WriteAllText(oldConfig,J(new{projects=new[]{new{id="assembly",label="Legacy",root=old,store=oldStore,projectFile=Path.Combine(old,"project.cproj"),approval=oldDigest}}}));
            await using var legacy=await StartHome(oldConfig);
            await using var p=await browser.NewPage(legacy.Url);
            await p.Fill(Q("#home-token"),legacy.Token);await p.Click(Q("#home-connect"));
            await p.Wait("!"+Q("#catalog")+".hidden");await p.Click(Q("[data-open-project=assembly]"));
            await p.Wait(editor+"?.ready");
            That((await p.Eval(Inside("call('/api/rig/root-plan',{}).then(p=>p.jointLimit)"))).I()==32,"Legacy pack capacity");
            Console.WriteLine("FBX prior provider retained 32 joint limit");
        }
        int savedRevision=late?9:5;
        string second="",draft="";
        var broken=new List<string>();
        int resources=glb?4:3;
        string fbxFile=Path.Combine(tools.Root,"basis.fbx"),model="",invalidModel="";
        string Plan(string key)=>"call('/api/rig/part-plan?source='+encodeURIComponent("+J(key)+"),{})";
        for(int step=0;step<(late?3:2);step++){
            await using var host=await StartHome(local);
            await using var page=await browser.NewPage(host.Url);
            await page.Fill(Q("#home-token"),host.Token);await page.Click(Q("#home-connect"));
            await page.Wait("!"+Q("#catalog")+".hidden");await page.Click(Q("[data-open-project=assembly]"));
            await page.Wait(editor+"?.ready");
            async Task Open(string kind,string key){
                if((await page.Eval(F("#finder")+".hidden"))!.GetValue<bool>())await page.Click(F("#finder-toggle"));
                await page.Click(F("#finder-areas [data-area=visual]"));await page.Fill(F("#visual-kind"),kind);
                await page.Click(F("[data-visual-source='"+key+"']"));
                await page.Wait(Inside(Page.State(key,"document")+"?.rigEditor"));
            }
            async Task Save(string state,int rev){
                await page.Wait(Inside(state+".dirty&&!"+state+".pending"));await page.Click(Inside(state+".save"));
                await page.Wait(Inside("!"+state+".dirty&&!"+state+".pending"));
                That(Frames(store).Count==rev,"Unexpected save scope");
            }
            async Task<string> Value(string state)=>(await page.Eval(Inside(state+".saved.value"))).S();
            if(step==0){
                string image=Path.Combine(tools.Root,"linked.png");File.WriteAllBytes(image,PicturePng(255,0,0));
                await page.Click(Q("#resource-toggle"));await page.Wait(editor+".resources");
                async Task<string> Import(string path,int revision){
                    await page.ChooseFile("#resource-file",path);await page.Wait(editor+".resourceDraft!=null");
                    string next=(await page.Eval(editor+".resourceDraft.id")).S();
                    await page.Click(Q("#resource-import"));await page.Wait(editor+".resources.revision==="+revision+"&&!"+editor+".resourceDraft");
                    return next;
                }
                if(!glb)obj=await Import(fileName,1);
                png=await Import(image,glb?1:2);
                string end=Path.Combine(tools.Root,"end.png");File.WriteAllBytes(end,PicturePng(0,0,255));blue=await Import(end,glb?2:3);
                if(fbx&&!skin){
                    File.WriteAllBytes(fbxFile,FbxBytes());
                    model=await Import(fbxFile,++resources);
                    string cycle=Path.Combine(tools.Root,"cycle.fbx");File.WriteAllBytes(cycle,FbxBytes(issue:"cycle"));
                    invalidModel=await Import(cycle,++resources);
                }
                await page.Click(Q("#resource-close"));
                if(first){
                    That((await page.Eval(Inside("call('/api/rig/picture-choices').then(()=>0,e=>e.status)")))!.GetValue<int>()==403,"Pictures exposed before plan");
                    await page.Eval(Inside("openObject('Example.RigAsset::EntryBody').then(()=>true)"));
                    await page.Wait(Inside(bone+"?.input"));
                    await page.Fill(Inside(bone+".input"),"return 718;");
                }else{
                    await Open("Bone",rig);
                    await page.Fill(K("rig-mode"),"bind");await page.Fill(K("rig-joint"),"tower");await page.Fill(K("rig-bind-translation-0"),"8.5");
                }
                draft=(await page.Eval(Inside(bone+".input.value"))).S();
                if(first)That(draft=="return 718;"&&(await page.Eval(Inside(bone+".dirty")))!.GetValue<bool>(),"Expected separate draft");
                if((await page.Eval(F("#finder")+".hidden"))!.GetValue<bool>())await page.Click(F("#finder-toggle"));
                await page.Click(F("#finder-areas [data-area=visual]"));await page.Fill(F("#visual-kind"),"Bone");
                await page.Click(F("#finder-create"));
                var launch=F("#new-root-rig");
                string R(string key)=>K("root-"+key);
                if(!(await page.Eval("!"+launch+".hidden"))!.GetValue<bool>())
                    throw new InvalidOperationException("No create button: "+await page.Eval(Inside("call('/api/rig/root-plan',{}).then(()=>200,e=>e.status)")));
                if(first)That((await page.Eval(Inside("!document.querySelector('[data-visual-source]')")))!.GetValue<bool>(),"Unexpected visual asset");
                await page.Click(launch);await page.Wait(R("joint")+"?.options.length===1&&"+R("save")+".disabled");
                await page.Click(R("add"));await page.Click(R("cancel"));
                That(Frames(store).Count==0,"Root cancel wrote a frame");
                Console.WriteLine("Root cancelled at r0 with existing private draft");
                // Use real session plans and deliberately invalid requests. No successful test write through this path.
                var refused=await page.Eval(Inside("""
                  (async()=>{
                    const expired=await call('/api/rig/root-plan',{}),plan=await call('/api/rig/root-plan',{});
                    const t={translation:[0,0,0],rotation:[0,0,0,1],scale:[1,1,1]};
                    const pic=(await call('/api/rig/picture-choices'+(plan.source?'?source='+plan.source:''))).resources[0];
                    const model={schemaVersion:1,id:plan.rig.split('::')[1],joints:[{id:'Root',name:'Root',parent:null,bind:t}],
                      actions:[{id:'Open',meaning:'Open',keyPoses:['Start','End'].map(id=>({id,transforms:{Root:t}})),
                       deltas:[{from:'Start',to:'End',duration:1,easing:[0,0,1,1]}]}]};
                    for(const patch of [(r,q)=>q.plan=expired,(r,q)=>q.plan={...plan,rig:plan.source},r=>r.id='Crane',r=>r.actions=[],
                     r=>r.joints.push({id:'Leaf',name:'Twin',parent:'Leaf',bind:t}),r=>r.joints.push(r.joints[0]),
                     r=>r.joints[0].bind.scale[1]=0,r=>r.actions[0].deltas[0].duration=0,(r,q)=>q.first={...q.first,hash:'0'.repeat(64)}]){
                      const rig=structuredClone(model),request={plan,name:'Rig',first:pictureRef(pic),last:pictureRef(pic),part:true};
                      patch(rig,request);request.document=JSON.stringify(rig);
                      if(await call('/api/rig/root-save',request).then(()=>0,e=>e.status)!==409)return false;
                    }
                    return true;
                  })()
                  """));
                That(refused!.GetValue<bool>()&&Frames(store).Count==0,"Invalid registration did not fail atomically");
                Console.WriteLine("Root stale token, foreign owner, missing action, cycle, duplicate, scale, duration, PNG rejected r0");
                await page.Click(F("#finder-create"));await page.Click(launch);await page.Wait(R("joint")+"?.options.length===1");
                created=(await page.Eval(F("dialog[data-root-rig]")+".dataset.rootRig")).S();
                render="Example.RigAsset::D"+created[^24..];parts="Example.RigAsset::P"+created[^24..];
                await page.Fill(R("name"),"Rig");if(!late)await page.Click(R("parts"));
                if(skin){
                    await page.ChooseFileInFrame(R("glb"),modelFile,()=>page.Click(R("glb")));
                    await page.Wait(R("glb-apply")+"||"+R("glb-info")+".textContent.includes('가져올 수 없습니다')");
                    Console.WriteLine("Model file selection "+await page.Eval(R("glb-info")+".textContent"));
                    That((await page.Eval("!!"+R("glb-apply")))!.GetValue<bool>(),"Import unavailable");
                    await page.Click(R("glb-source"));await page.Wait(editor+".resourceDraft?.file.name==="+J(Path.GetFileName(modelFile)));
                    obj=(await page.Eval(editor+".resourceDraft.id")).S();
                    await page.Click(Q("#resource-import"));await page.Wait(editor+".resources.revision===3&&!"+editor+".resourceDraft");
                    resources=3;
                    foreach(string issue in fbx?new[]{"weights","range","cycle"}:rich?new[]{"rich-normal","rich-uv","rich-last"}:new[]{"weight","joint","repeat","nan","inverse","singular","more","basis"}){
                        string folder=Path.Combine(tools.Root,issue);Directory.CreateDirectory(folder);
                        var invalid=Path.Combine(folder,fbx?"broken.fbx":"twins.glb");File.WriteAllBytes(invalid,fbx?FbxBytes(issue:issue,skin:true):GlbBytes("skin-"+issue));
                        broken.Add(await Import(invalid,++resources));
                    }
                    await page.Click(Q("#resource-close"));await page.Click(R("glb-apply"));
                    await page.Wait(R("joint")+".options.length==="+(full?100:real?2:3));await page.Fill(R("joint"),tip);
                }
                else if(fbx)await SelectFbx(page,R,F,model,invalidModel);
                else if(glb)obj=await SelectGlb(page,R,modelFile,store);
                else{
                    await page.Click(R("add"));await page.Fill(R("label"),"Twin");await page.Fill(R("translation-1"),"2");
                    await page.Click(R("add"));await page.Fill(R("label"),"Twin");await page.Fill(R("parent"),"Root");await page.Fill(R("parent"),"Joint1");
                    await page.Fill(R("scale-0"),"0");await page.Wait(R("joint")+".disabled");
                    await page.Fill(R("scale-0"),"1.5");await page.Fill(R("rotation-2"),"30");await page.Fill(R("translation-0"),"1");
                }
                await page.Fill(R("action"),"Open");await page.Fill(R("meaning"),"Open");
                await page.Click(R("Start"));await page.Click(R("End"));await page.Fill(R(real?"rotation-0":"translation-0"),real?"60":full?"0.4":"5");
                foreach(var (key,item) in new[]{("Start",png),("End",blue)}){
                    await page.Click(R("picture-"+key));await page.Click(F("[data-source-id='"+item+"']"));await page.Click(F("[data-source-apply]"));
                    await page.Wait(R("picture-"+key)+".title==="+J(item));
                }
                await page.Fill(R("seconds"),"0");await page.Wait(R("save")+".disabled");await page.Fill(R("seconds"),"1");
                That(Frames(store).Count==0&&host.Results==0,"Preview persisted");
                await page.Click(R("save"));
                await page.Wait("!"+R("save")+"||!"+R("save")+".disabled");
                if((await page.Eval("!!"+R("save")))!.GetValue<bool>())throw new InvalidOperationException("Root save "+await page.Eval(F("dialog[data-root-rig] [role=status]")+".textContent"));
                var root=Page.State(created,"document");
                await page.Wait(Inside(root+"?.rigEditor"));
                saved=await Value(root);
                if(glb&&!skin)CheckGlb(saved);
                if(fbx&&!skin){
                    CheckFbxJoints(Parse(saved)["joints"]!,112);
                    string asset=editor+".resources.items.find(x=>x.id==="+J(model)+")";
                    That((await page.Eval("fetchResourceCopy("+editor+","+asset+").then(r=>r.item.hash)")).S()==
                        Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(fbxFile))),"Archived FBX bytes changed");
                }
                That(Frames(store).Count==1&&Parse(saved)["joints"]![real?1:2]!["parent"].S()==(real?"Root":"Joint1")&&
                    (await page.Eval(Inside(bone+".input.value"))).S()==draft,"Creation or draft scope");
                if(late){
                    var changes=Frames(store)[0].Commit["Changes"]!.AsArray();
                    That(changes.Count==4&&changes.All(x=>new[]{created,render}.Contains(x!["Target"]!["ObjectId"].S()))&&
                        (await page.Eval(Inside("!"+root+".saved.motionParts")))!.GetValue<bool>(),"Implicit Part");
                    Console.WriteLine("Late r1 Rig and Render only, two markers and two documents");
                }else Console.WriteLine("Root registered Rig Render Part in r1, nested Twin joints, prior draft unchanged");
                string B(string key)=>Inside(root+".rigEditor.panel.querySelector('[data-part=rig-"+key+"]')");
                await page.Fill(B("mode"),"bind");await page.Fill(B("joint"),real?tip:"Joint1");
                await page.Fill(B("bind-translation-1"),"3");await Save(root,2);
                await page.Click(B("undo"));await Save(root,3);That(await Value(root)==saved,"Post-registration undo");
                Console.WriteLine("Root explicit edit r2 restored r3");
                if((await page.Eval(F("#finder")+".hidden"))!.GetValue<bool>())await page.Click(F("#finder-toggle"));
                await page.Click(F("#finder-areas [data-area=visual]"));await page.Fill(F("#visual-kind"),"Bone");
                await page.Click(F("[data-create-variant='"+created+"']"));
                var select=F("dialog[data-variant-create][open] select");
                await page.Wait(select+"?.options.length>1");await page.Fill(select,"$new");await page.Fill(K("variant-new-name"),"Rig");
                await page.Click(K("variant-start"));await page.Wait(V("variant-save")+"?.isConnected");
                await page.Fill(V("variant-joint"),tip);await page.Fill(V("rig-bind-translation-0"),"7");
                await page.Click(V("variant-save"));await page.Wait("!"+V("variant-save"));
                variant=(await page.Eval(Inside("call('/api/rig/variant-slots?source="+created+"').then(r=>r.slots[0].id)"))).S();
                if(late){
                    var old=await page.Eval(Inside(Plan(created)));
                    if((await page.Eval(F("#finder")+".hidden"))!.GetValue<bool>())await page.Click(F("#finder-toggle"));
                    await page.Click(F("#finder-areas [data-area=visual]"));await page.Fill(F("#visual-kind"),"Bone");
                    await page.Click(F("#finder-create"));await page.Click(launch);await page.Wait(R("joint")+"?.options.length===1");
                    second=(await page.Eval(F("dialog[data-root-rig]")+".dataset.rootRig")).S();
                    await page.Fill(R("name"),"Rig");await page.Fill(R("action"),"Open");await page.Fill(R("meaning"),"Open");
                    await page.Fill(R("seconds"),"1");await page.Click(R("Start"));await page.Click(R("End"));
                    foreach(var (key,item) in new[]{("Start",png),("End",blue)}){
                        await page.Click(R("picture-"+key));await page.Click(F("[data-source-id='"+item+"']"));await page.Click(F("[data-source-apply]"));
                        await page.Wait(R("picture-"+key)+".title==="+J(item));
                    }
                    await page.Click(R("save"));await page.Wait(Inside(Page.State(second,"document")+"?.rigEditor"));
                    That(second!=created&&(await page.Eval(Inside("call('/api/rig/part-register',"+old!.ToJsonString()+").then(()=>0,e=>e.status)")))!.GetValue<int>()==409&&
                        Frames(store).Count==5&&(await page.Eval(Inside(bone+".input.value"))).S()==draft,"Stale request changed data");
                    Console.WriteLine("Late r4 variant, r5 namesake Rig, obsolete plan refused, no Part through first restart");
                    Same(source,original);continue;
                }
            }
            if(late&&step==1){
                await Open("Bone",created);
                var root=Page.State(created,"document");
                That(await Value(root)==saved&&(await page.Eval(Inside("!"+root+".saved.motionParts")))!.GetValue<bool>(),"Unexpected Part after restart");
                await page.Fill(K("rig-joint"),real?tip:"Joint1");await page.Fill(K("rig-bind-translation-1"),"3.5");
                var pending=(await page.Eval(Inside(root+".input.value"))).S();
                That(pending!=saved,"Rig draft missing");
                await page.Eval(Inside("openObject('Example.RigAsset::EntryBody').then(()=>true)"));
                await page.Wait(Inside(bone+"?.input"));await page.Fill(Inside(bone+".input"),draft);
                var plan=(await page.Eval(Inside(Plan(created))))!.AsObject();
                foreach(var foreign in new[]{variant,second,"Foreign.Project::Rig"}){
                    plan["source"]=foreign;
                    That((await page.Eval(Inside("call('/api/rig/part-register',"+plan.ToJsonString()+").then(()=>0,e=>e.status)")))!.GetValue<int>()==409,"Invalid owner accepted");
                    if(foreign!=second)That((await page.Eval(Inside(Plan(foreign)+".then(()=>0,e=>e.status)")))!.GetValue<int>()==403,"Invalid source planned");
                }
                if((await page.Eval(F("#finder")+".hidden"))!.GetValue<bool>())await page.Click(F("#finder-toggle"));
                await page.Click(F("#finder-areas [data-area=visual]"));await page.Fill(F("#visual-kind"),"Bone");
                var launch=F("[data-create-part='"+created+"']");
                await page.Click(launch);await page.Wait(K("part-cancel"));
                await page.Click(K("part-cancel"));await page.Wait("!"+K("part-cancel"));
                That(Frames(store).Count==5,"Cancel persisted");
                await page.Click(launch);await page.Wait(K("part-register"));
                parts=(await page.Eval(F("dialog[data-part-create]")+".dataset.partCreate")).S();
                await page.Click(K("part-register"));
                await page.Wait(Inside(Page.State(parts,"document")+"?.rigEditor"));
                var changes=Frames(store)[^1].Commit["Changes"]!.AsArray();
                That(Frames(store).Count==6&&changes.Count==2&&changes.All(c=>c!["Target"]!["ObjectId"].S()==parts)&&
                    (await page.Eval(Inside(Plan(created)+".then(()=>0,e=>e.status)")))!.GetValue<int>()==403&&
                    (await page.Eval(Inside(root+".saved.motionParts==="+J(parts)+"&&"+root+".dirty&&"+root+".input.value==="+J(pending)+"&&!!document.querySelector('[data-part=track-mesh-load]')")))!.GetValue<bool>()&&
                    await Value(root)==saved,"Part not isolated or not connected");
                Console.WriteLine("Late r6 empty Part only, cancel, wrong project, variant, namesake, duplicate refused, open Motion and drafts retained");
            }
            if(step==0||late&&step==1){
                await Open("Mesh",parts);
                if(skin){
                    await page.Wait(C("skin-load"));await page.Click(C("skin-load"));await page.Wait(C("skin-file")+".options.length==="+(broken.Count+2));
                    var partState=Page.State(parts,"document");
                    var pendingRoot=Page.State(created,"document");
                    var pendingText=(await page.Eval(Inside(pendingRoot+".input.value"))).S();
                    foreach(string bad in broken){
                        await page.Fill(C("skin-file"),bad);
                        await page.Wait(C("skin-status")+".dataset.result!=='pending'");
                        string refusal=(await page.Eval(C("skin-status")+".textContent")).S();
                        Console.WriteLine("Skin invalid "+refusal);
                        That((await page.Eval(C("skin-status")+".dataset.result==='refused'"))!.GetValue<bool>(),"Invalid skin check "+refusal);
                        That((await page.Eval(C("skin-apply")+".disabled"))!.GetValue<bool>(),"Invalid skin offered");
                    }
                    async Task SelectSkin(){
                        await page.Fill(C("skin-file"),obj);await page.Wait(C("skin-status")+".dataset.result!=='pending'");
                        if(full){
                            That((await page.Eval(C("skin-status")+".dataset.result==='ready'"))!.GetValue<bool>(),"Character skin refused "+await page.Eval(C("skin-status")+".textContent"));
                            await page.Fill(C("skin-vertex"),"5124");
                            var value=(await page.Eval(C("skin-weights")+".textContent")).S();
                            That(value.Contains("Joint2 100%"),value);
                            Console.WriteLine("FBX character vertex 5124 "+value);return;
                        }
                        if(real){
                            That((await page.Eval(C("skin-status")+".dataset.result==='ready'"))!.GetValue<bool>(),"Real skin refused "+await page.Eval(C("skin-status")+".textContent"));
                            await page.Fill(C("skin-vertex"),"4");
                            var readout=(await page.Eval(C("skin-weights")+".textContent")).S();
                            That(readout.Contains("Root 73.8602%")&&readout.Contains("Joint4 26.1398%"),"Mixed vertex "+readout);
                            Console.WriteLine("Skin reference vertex 4 "+readout);
                            return;
                        }
                        That((await page.Eval("!!"+C("skin-weights")+"?.textContent.includes('Joint2 25%')"))!.GetValue<bool>(),"Expected valid skin "+await page.Eval(C("skin-status")+".textContent"));
                        That((await page.Eval(C("skin-weights")+".textContent.includes('Joint1 75%')"))!.GetValue<bool>(),"Palette order");
                    }
                    await SelectSkin();await page.Click(C("skin-cancel"));
                    That(Frames(store).Count==6&&(await page.Eval(Inside("!"+partState+".dirty")))!.GetValue<bool>(),"Cancel modified Part");
                    var invalids=await page.Eval(Inside("""
                        (async()=>{
                          const part=PART, list=await call('/api/rig/mesh-choices?source='+part);
                          const {id,hash}=list.skins.find(row=>row.id===FILE);
                          const q={part,rig:list.rigId,rigVersion:list.rigVersion,partVersion:list.motion.version,id,hash};
                          for(const patch of [{rigVersion:0},{partVersion:0},{rig:OTHER},{hash:'0'.repeat(64)},...list.skins.filter(r=>r.id!==id).map(({id,hash})=>({id,hash}))])
                            if(await call('/api/rig/skin-check',{...q,...patch}).then(()=>0,e=>e.status)!==409)return false;
                          return true;
                        })()
                        """.Replace("PART",J(parts)).Replace("FILE",J(obj)).Replace("OTHER",J(second))));
                    That(invalids!.GetValue<bool>(),"Bad GLB, foreign owner or stale versions accepted");
                    await SelectSkin();await page.Click(C("skin-apply"));
                    await page.Wait(Inside(partState+".dirty"));
                    That(Frames(store).Count==6,"Skin applied before Save");
                    await Save(partState,7);linked=await Value(partState);
                    var link=Parse(linked)["skin"]!;
                    That(link["id"].S()==obj&&link["hash"].S()==Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(modelFile)))&&
                        (fbx?link["joints"]!.AsArray().Count==(full?100:3)&&link["joints"]![2]!["id"].S()=="Joint2":real?link["joints"]![0]!["id"].S()=="Root"&&link["joints"]![1]!["id"].S()=="Joint4":link["joints"]![0]!["id"].S()=="Joint2"&&link["joints"]![2]!["id"].S()=="Joint1"),"Wrong source or map");
                    await page.Click(C("undo"));await Save(partState,8);
                    That(Parse(await Value(partState))["schemaVersion"].I()==1,"Expected empty v1");
                    await page.Click(C("undo"));await Save(partState,9);
                    That(await Value(partState)==linked&&(await page.Eval(Inside(pendingRoot+".input.value"))).S()==pendingText&&
                        (await page.Eval(Inside(bone+".input.value"))).S()==draft&&host.Results==0,"Skin restore or other drafts");
                    layer="Skin";Console.WriteLine("Skin exact model ID and hash, "+broken.Count+" invalid inputs, stale/foreign, cancel, r7 Save r8 empty v1 r9 exact restore, drafts protected");
                    Same(source,original);continue;
                }
                await page.Click(C("load"));await page.Wait(C("target")+".options.length===3");
                if(capturedMesh!=null)That((await page.Eval(C("skin-load")+".closest('fieldset').hidden"))!.GetValue<bool>(),"v1 provider offered skin");
                await page.Fill(C("name"),"Arm");await page.Fill(C("mesh"),obj);await page.Fill(C("target"),variant);
                await page.Fill(C("joint"),"Joint2");await page.Click(C("add"));
                var state=Page.State(parts,"document");await Save(state,late?7:5);linked=await Value(state);
                if(late){
                    await page.Click(C("undo"));await Save(state,8);
                    That(Parse(await Value(state))["parts"]!.AsArray().Count==0,"Part Undo did not restore empty document");
                    await page.Click(C("undo"));await Save(state,9);
                    That(await Value(state)==linked,"Mesh restore");
                }
                layer=Parse(linked)["parts"]![0]!["layers"]![0]!["id"].S();
                That((await page.Eval(Inside(bone+".input.value"))).S()==draft&&host.Results==0,"Draft or Run leak");
                Console.WriteLine(late?"Late Mesh Joint2 r7, empty r8 and restored r9, Entry draft pending":"Root variant r4, exact Part Joint2 r5, pending source preserved");
            }else{
                await Open("BoneVariant",variant);await Open("Mesh",parts);await Open("Motion",render);await Open("Motion",created);
                That(await Value(Page.State(created,"document"))==saved&&await Value(Page.State(parts,"document"))==linked,"Restart mismatch");
                var poses=new List<JsonNode>();
                for(int i=0;i<=2;i++){
                    var shot=(await page.Eval(Inside("call('/api/rig/preview',{parts:true,id:"+J(parts)+",action:'Open',time:"+i+"*.5,plane:'front',loop:false})")))!;
                    if(full){
                        var data=shot["attachment"]!;
                        var verts=data["vertices"]!.AsArray();
                        That(verts.Count==15372&&data["triangles"]!.AsArray().Count==30720&&
                            Math.Abs(verts[5124]![0].D()-.2*i)<.0001&&Math.Abs(verts[5124]![2].D()-.94)<.0001&&
                            Math.Abs(verts[0]![0].D()+.1)<.0001,"FBX character deformation");
                        Console.WriteLine("FBX 15372 vertices 30720 triangles t="+i*.5+" X="+verts[5124]![0]);
                        poses.Add(shot);continue;
                    }
                    if(real){
                        That(shot["picture"]!["picture"]!["id"].S()==(i==2?blue:png),"Reference picture");
                        RiggedSimplePose(shot["attachment"]!,modelFile,i);
                        poses.Add(shot);continue;
                    }
                    That(shot["picture"]!["picture"]!["id"].S()==(i==2?blue:png)&&
                        Math.Abs(shot["attachment"]!["vertices"]![0]![0].D()-(1+(skin?.5:2)*i))<.0001,"Home position or picture");
                    if(glb)That(Math.Abs(shot["attachment"]!["vertices"]![0]![1].D()-1)<.0001&&
                        Math.Abs(shot["attachment"]!["vertices"]![0]![2].D()-5)<.0001,"GLB world basis");
                    if(skin){
                        var sample=shot["attachment"]!;
                        // Only Joint2 moves +4 along world X. Weights per vertex are .25,1,0.
                        var expected=Parse("[[1,1,5],[2,1,5],[1,2,6]]");
                        for(int v=0;v<3;v++)for(int k=0;k<3;k++){
                            double value=expected[v]![k].D()+(k==0?i*new[]{.5,2,0}[v]:0);
                            That(Math.Abs(value-sample["vertices"]![v]![k].D())<.0001,"Independent linear blend mismatch");
                        }
                        if(rich){
                            That(JsonNode.DeepEquals(sample["triangles"],Parse("[[2,0,1],[3,4,5]]"))&&
                                sample["groups"]![1]!["start"].I()==3&&sample["groups"]![1]!["first"].I()==1,"Second primitive");
                            for(int v=0;v<3;v++){
                                That(JsonNode.DeepEquals(sample["vertices"]![v],sample["vertices"]![v+3])&&
                                    JsonNode.DeepEquals(sample["uvs"]![v],sample["uvs"]![v+3])&&
                                    Math.Abs(sample["normals"]![v+3]![2].D()-1)<1e-5,"Normal or UV");
                            }
                            That(Math.Abs(sample["uvs"]![4]![0].D()-32768d/65535)<1e-10,"Normalized ushort UV");
                            Console.WriteLine("Skin two primitives, rebased indices, unit normals and normalized UV matched");
                        }else That(JsonNode.DeepEquals(sample["triangles"],Parse("[[2,0,1]]")),"GLB skin topology");
                        Console.WriteLine("Skin t="+(i*.5)+" xyz "+sample["vertices"]!.ToJsonString());
                    }
                    else if(glb){
                        var mesh=shot["attachment"]!;
                        That(JsonNode.DeepEquals(mesh["triangles"],Parse("[[2,0,1],[3,4,5]]")),"Saved GLB indices");
                        if(i==0){
                            var expected=Parse("[[1,1,5],[2,1,5],[1,2,6],[2,4,6],[2,6,6],[1,4,7]]");
                            for(int v=0;v<6;v++)for(int a=0;a<3;a++)
                                That(Math.Abs(mesh["vertices"]![v]![a].D()-expected[v]![a].D())<.0001,"Rigid local conversion changed scene");
                            Console.WriteLine("GLB Joint2 rigid OBJ at Start matched all six node-transformed vertices and both triangles after restart");
                        }
                    }
                    poses.Add(shot);
                }
                if(!skin)Console.WriteLine("Root restart Home sampled 0/.5/1 seconds Joint2 X 1/3/5 red/red/blue");
                var owners=(await page.Eval(Inside("call('/api/rig/motion-owners').then(d=>d.owners)")))!.AsArray();
                That((late?owners.Count==2&&owners.Any(r=>r!["id"].S()==second):first?owners.Count==1:owners.Count==2&&owners.Single(r=>r!["id"].S()==rig)!["nativeId"].S()=="Crane")&&
                    owners.Single(r=>r!["id"].S()==created)!["nativeId"].S()==created.Split("::")[1],"Missing native identity");
                var root=Page.State(created,"document");
                var view=root+".rigEditor.views[0]";
                await page.Fill(K("rig-action"),"Open");
                await page.Click(Inside(view+".refresh"));await page.Wait(Inside("!"+view+".busy&&"+view+".value"));
                await page.Fill(Inside(view+".action"),"Open");await page.Fill(Inside(view+".time"),"0");
                await page.Wait(Inside("!"+view+".busy&&"+view+".value?.pose.time===0&&"+view+".value.action==='Open'"));
                await page.Click(K("track-mesh-load"));if(!skin)await page.Wait(K("track-mesh-target")+".options.length===2");else await page.Wait(K("track-mesh")+".options.length===2");
                if(!skin)await page.Fill(K("track-mesh-target"),variant);await page.Fill(K("track-mesh"),layer);
                await page.Wait(Inside("!"+view+".busy&&"+view+".value?.motionMesh?.layer==="+J(layer)));
                async Task FrameEvidence(int n){
                    if(!real)return;
                    string canvas=K("track-projection");
                    var image=(await page.Eval(canvas+".toDataURL('image/png')")).S();
                    int pixels=(await page.Eval("((c)=>{const d=c.getContext('2d').getImageData(0,0,c.width,c.height).data;let n=0;for(let i=0;i<d.length;i+=4)if(d[i+1]>d[i]*1.25&&d[i+1]>d[i+2]*1.25)n++;return n})("+canvas+")")).I();
                    Console.WriteLine("Skin actual Home frame "+n+" green pixels "+pixels);
                    File.WriteAllBytes(Path.Combine(tools.Root,"RiggedSimple-"+n+".png"),Convert.FromBase64String(image.Split(',')[1]));
                    That(pixels>10,"Base color missing in Home");
                }
                await FrameEvidence(0);
                await page.Fill(K("track-time"),"0.5");
                await page.Wait(Inside("!"+view+".busy&&"+view+".value?.pose.time===.5&&"+view+".value?.motionMesh?.layer==="+J(layer)));
                That(JsonNode.DeepEquals(await page.Eval(Inside(view+".value.motionAttachment.vertices")),poses[1]["attachment"]!["vertices"])&&
                    Frames(store).Count==savedRevision,"Motion layer or preview wrote data");
                await FrameEvidence(1);
                if(!real&&capturedMesh==null&&late)
                {
                    // Use only the generated local sample, never third-party mesh bytes.
                    string ui=root+".rigEditor",frame=ui+".axisEditor?.frame";
                    string Control(string key)=>Inside(ui+".controls.querySelector('[data-part="+key+"]')");
                    await page.Fill(Control("rig-joint"),"Joint2");
                    await page.Click(Control("joint-open"));await page.Wait(Control("joint-frame")+"!=null");
                    await page.Fill(Control("joint-frame"),"15");
                    await page.Wait(Inside(frame+"?.cursor===15&&!!"+frame+"?.mesh"));
                    var preview=await page.Eval(Inside(frame+".mesh.vertices"));
                    void SameVertices(JsonNode? verts,JsonNode? reference){
                        That(verts!.AsArray().Count==reference!.AsArray().Count,"Vertex count");
                        for(int v=0;v<verts.AsArray().Count;v++)for(int k=0;k<3;k++)
                            That(Math.Abs(verts[v]![k].D()-reference[v]![k].D())<.0001,"Draft vs confirmed vertex "+v+" component "+k);
                    }
                    SameVertices(preview,poses[1]["attachment"]!["vertices"]);
                    await page.Click(Control("joint-add"));
                    var baseX=double.Parse((await page.Eval(Control("joint-translation-0")+".value")).S(),System.Globalization.CultureInfo.InvariantCulture);
                    await page.Viewport(1500,1000);
                    string front=Inside(ui+".controls.querySelector('canvas[data-authored-plane=front]')");
                    string beforeImage=(await page.Eval(front+".toDataURL()")).S();
                    var v0=await page.Eval(Inside(frame+".mesh.vertices"));
                    await page.Fill(Control("joint-translation-0"),(baseX+4).ToString(System.Globalization.CultureInfo.InvariantCulture));
                    var v1=await page.Eval(Inside(frame+".mesh.vertices"));
                    for(int v=0;v<v1!.AsArray().Count;v++){
                        var difference=full?(v>=2562&&v<12810?4:0):skin?new[]{1,4,0}[v%3]:4;
                        That(Math.Abs(v1[v]![0].D()-v0![v]![0].D()-difference)<.0001,"Incorrect local deformation "+v+" "+v1[v]!.ToJsonString());
                    }
                    That((await page.Eval(front+".toDataURL()")).S()!=beforeImage,"Live projection did not change");
                    await page.Eval(front+".scrollIntoView({block:'center'})");
                    await page.Capture(Path.Combine(tools.Evidence,skin?"joint-weighted.png":"joint-rigid.png"));
                    await page.Fill(Control("joint-frame"),"30");
                    await page.Wait(Control("joint-image")+".getAttribute('src')?.startsWith('blob:')&&"+Control("joint-image-note")+".textContent.length>0");
                    await page.Eval(Control("joint-image")+".scrollIntoView({block:'center'})");
                    await page.Capture(Path.Combine(tools.Evidence,skin?"joint-skin.png":"joint-layer.png"));
                    var bluePixel=await page.Eval("((img)=>{const c=document.createElement('canvas').getContext('2d');c.drawImage(img,0,0);return c.getImageData(0,0,1,1).data[2]} )("+Control("joint-image")+")");
                    That(bluePixel.I()>100,"Draft last picture");
                    That(Frames(store).Count==savedRevision&&await Value(root)==saved&&await Value(Page.State(parts,"document"))==linked,"Draft leaked into store");
                    SameVertices(await page.Eval(Inside(view+".value.motionAttachment.vertices")),preview);
                    Console.WriteLine((skin?"Skin":"Part")+" private preview t=.5 agreed with native geometry, local dx4 changed vertices "+(full?"4 and 0":skin?"1/4/0":"4")+" and kept confirmed geometry, last picture blue");
                    await page.Click(Inside(root+".reset"));await page.Wait(Inside("!"+root+".dirty"));
                    if((await page.Eval(Control("joint-open")+".parentNode.open"))!.GetValue<bool>())await page.Click(Control("joint-open"));
                }

                Console.WriteLine(skin?"Skin Motion exact after restart":late?"Late second restart, two Motion owners, exact variant and layer":first?"First sole Motion owner, exact target and layer XYZ confirmed":"Root legacy Crane and new ID selectable, Motion target and layer XYZ confirmed");
                if(late){
                    if((await page.Eval(K("track-repeat")+".checked"))!.GetValue<bool>())await page.Click(K("track-repeat"));
                    await page.Click(K("track-play"));
                    await page.Wait(Inside("!"+view+".playing&&!"+view+".busy&&"+view+".value?.pose.time===1&&"+view+".value?.motionMesh?.layer==="+J(layer)));
                    That(JsonNode.DeepEquals(await page.Eval(Inside(view+".value.motionAttachment.vertices")),poses[2]["attachment"]!["vertices"]),"Playback endpoint");
                    await FrameEvidence(2);
                    await page.Fill(K("track-time"),"0.5");await page.Wait(Inside("!"+view+".busy&&"+view+".value?.pose.time===.5"));
                    Console.WriteLine("Late Motion playback reached End and returned to midpoint");
                }
                if(play)That((await page.Eval(editor+".playerAvailable"))!.GetValue<bool>(),"Missing linked game input");
                if(play||late&&!glb)await page.Fill(Q("#run-target"),OperatingSystem.IsWindows()?"windows":"linux");
                await page.Click(Q("#include-resources"));if(play)await page.PointerClick(Q("#run"));else await page.Click(Q("#run"));
                await page.Wait(editor+".jobs.some(j=>j.state==='awaiting-approval'||j.state==='failed')",120);
                if(!(await page.Eval(editor+".jobs.some(j=>j.state==='awaiting-approval')"))!.GetValue<bool>())
                    throw new InvalidOperationException("Preapproval failure "+await page.Eval(editor+".jobs.map(j=>j.message)"));
                string job=(await page.Eval(editor+".jobs.find(j=>j.state==='awaiting-approval')?.id")).S();
                var approval=await host.Review(job);
                That(approval["revision"].I()==savedRevision&&approval["resourceRevision"].I()==resources,"Wrong approval scope");
                await host.Command("approve "+job+" "+approval["approval"].S());
                if(play)await CheckMeshPlay(host,page,job,parts,full,9);
                for(int i=0;i<1800&&host.Results==0&&host.FailureReason(job)=="";i++)await Task.Delay(100);
                That(host.Results==1,"Run failed "+host.FailureReason(job));
                string artifact=await host.Artifact(job);
                var output=Parse(File.ReadAllText(Path.Combine(artifact,"reconstruction-receipt.json")))["stdout"].S();
                JsonNode Line(string label)=>Parse(output.Split('\n').Single(s=>s.StartsWith(label,StringComparison.Ordinal))[label.Length..]);
                bool Matches(JsonNode receipt,JsonNode mesh){
                    if(!full)return JsonNode.DeepEquals(receipt,mesh);
                    var coordinates=System.Text.Json.JsonSerializer.Deserialize<double[][]>(mesh["vertices"])!;
                    var faces=System.Text.Json.JsonSerializer.Deserialize<int[][]>(mesh["triangles"])!;
                    var normalized=System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new{coordinates,faces});
                    return receipt.S()==Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(normalized));
                }
                for(int i=0;i<3;i++)That(Matches(Line("KEY"+i+" "),poses[i]["attachment"]!)&&
                    JsonNode.DeepEquals(Line("FRAME"+i+" "),poses[i]["picture"]),"Runtime mismatch");
                if(!skin)That(Line("BOUND ")["targetBone"].S()==variant&&Line("BOUND ")["attachment"]!["vertices"]![0]![0].D()==7,"Bound variant mismatch");
                Console.WriteLine(skin?"Skin approved independent r9 exact XYZ, weights, topology and pictures":$"Root approved independent r{savedRevision} exact coordinates and pictures, variant x7");
                var drawing=Page.State(render,"document");
                string prior=await Value(drawing);
                await page.Fill(K("track-mesh"),"");await page.Click(Inside(view+".refresh"));
                await page.Wait(Inside("!"+view+".busy&&"+view+".value?.pose.time===.5&&"+view+".value.action==='Open'"));
                await page.Fill(K("rig-key-id"),"Middle");await page.Click(K("rig-promote"));
                await page.Fill(K("key-joint"),tip);await page.Fill(K("key-translation-0"),"4");
                await page.Click(F("[data-key-track=Open]"));await page.Click(F("[data-source-id='"+blue+"']"));
                await page.Click(F("[data-source-apply]"));
                async Task Both(int revision){
                    await page.Click(K("key-pair-save"));
                    await page.Wait(Inside(root+".saved.revision==="+revision+"&&"+drawing+".saved.revision==="+revision));
                    That(Frames(store).Count==revision&&await Value(Page.State(parts,"document"))==linked,"Pair affected Part");
                }
                await Both(savedRevision+1);
                That(Parse(await Value(root))["actions"]![0]!["keyPoses"]![1]!["id"].S()=="Middle"&&
                    Parse(await Value(drawing))["object"]!["pictureTracks"]![0]!["frames"]![1]!["picture"]!["id"].S()==blue,"New key not linked");
                int layerEdits=0;
                if(late&&!glb){
                    // The same managed files now have a different placement, interpolated
                    // motion and picture binding. Publish only the changed data.
                    string state=Page.State(parts,"document");
                    await page.Click(C("load"));await page.Wait(C("target")+".options.length===3");
                    await page.Fill(C("part"),Parse(linked)["parts"]![0]!["id"].S());
                    That((await page.Eval(C("layer")+".value")).S()==layer,"Missing selected Part layer");
                    await page.Fill(C("position-x"),"2");await page.Click(C("replace"));
                    await page.Wait(Inside("JSON.parse("+state+".input.value).parts[0].layers[0].transform!=null"));
                    await page.Fill(C("part"),"");await page.Fill(C("name"),"Base");await page.Fill(C("mesh"),obj);
                    await page.Fill(C("target"),variant);await page.Fill(C("joint"),"Joint1");await page.Click(C("add"));
                    await page.Wait(Inside("JSON.parse("+state+".input.value).parts.length===2"));
                    await Save(state,savedRevision+2);
                }
                if(late&&(!glb||fbx)){
                    int revision=savedRevision+(skin?1:2);
                    await page.Wait(editor+".info.revision==="+revision);
                    if(play)await page.PointerClick(Q("#run"));else await page.Click(Q("#run"));
                    string next=editor+".jobs.find(j=>j.revision==="+revision+")";
                    await page.Wait(next+"?.state==='awaiting-approval'||"+next+"?.state==='failed'",120);
                    string id2=(await page.Eval(next+".id")).S();
                    var authorization=await host.Review(id2);
                    That(authorization["revision"].I()==revision&&authorization["resourceRevision"].I()==resources,"Wrong repeat scope");
                    await host.Command("approve "+id2+" "+authorization["approval"].S());
                    if(play)await CheckMeshPlay(host,page,id2,parts,full,10);
                    await page.Wait(next+".state==='completed'||"+next+".state==='failed'",180);
                    That((await page.Eval(next+".state")).S()=="completed","Data Run failed "+host.FailureReason(id2));
                    var secondArtifact=await host.Artifact(id2);
                    var secondOut=Parse(File.ReadAllText(Path.Combine(secondArtifact,"reconstruction-receipt.json")))["stdout"].S();
                    JsonNode ReadSample(string prefix)=>Parse(secondOut.Split('\n').Single(x=>x.StartsWith(prefix,StringComparison.Ordinal))[prefix.Length..]);
                    var expected=await page.Eval(Inside("call('/api/rig/preview',{parts:true,id:"+J(parts)+",action:'Open',time:.5,plane:'front',loop:false})"));
                    var midpoint=ReadSample("KEY1 ");
                    That(Matches(midpoint,expected!["attachment"]!),"Runtime and Home mesh disagree");
                    That(!JsonNode.DeepEquals(midpoint,Line("KEY1 ")),"Motion key did not change output");
                    That(ReadSample("FRAME1 ")["picture"]!["id"].S()==blue,"Stale picture in independent output");
                    string[] Hashes(string dir)=>Directory.GetFiles(dir,"*.dll",SearchOption.AllDirectories)
                        .Select(f=>Path.GetFileName(f)+"="+Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(f)))).Order().ToArray();
                    var hashes=Hashes(secondArtifact);
                    var metrics=await page.Eval(next+".diagnostics.cost");
                    File.WriteAllText(Path.Combine(tools.Evidence,"joint-layer-data.json"),J(new{before=Hashes(artifact),hashes,metrics}));
                    That(hashes.Length>0&&hashes.SequenceEqual(Hashes(artifact)),"Layer data changed executable DLL");
                    That(new[]{"compiledUnits","packs","links","contracts"}.All(k=>metrics![k].I()==0),"Layer data triggered recompilation");
                    if(skin)Console.WriteLine("FBX motion and picture r9->r10; "+hashes.Length+" identical DLL hashes, no compile or link");
                    else{
                        string state=Page.State(parts,"document");
                        var vertex=midpoint["vertices"]![0]!;
                        Console.WriteLine($"Updated layer origin {vertex.ToJsonString()}, confirmed origin {expected!["attachment"]!["vertices"]![0]}, picture matches {ReadSample("FRAME1 ")["picture"]!["id"].S()==blue}");
                        // X=4 plus a layer offset of 2 along the scaled, rotated joint's local X.
                        That(Math.Abs(vertex[0].D()-(4+3*Math.Cos(Math.PI/6)))<.0001,"Local layer transformed as world position");
                        Console.WriteLine("Mesh offset, motion and picture r9->r11 midpoint X3->6.598 red->blue; "+hashes.Length+" identical DLL hashes, no compile or link");
                        That(midpoint["groups"]!.AsArray().Count==2,"Two groups required");
                        // The paired save invalidates the previous confirmed sample.
                        await page.Fill(K("rig-action"),"Open");
                        await page.Click(Inside(view+".refresh"));await page.Wait(Inside("!"+view+".busy&&"+view+".value"));
                        await page.Fill(Inside(view+".action"),"Open");await page.Fill(Inside(view+".time"),"0");
                        await page.Wait(Inside("!"+view+".busy&&"+view+".value?.pose.time===0&&"+view+".value.action==='Open'"));
                        await page.Click(K("track-mesh-load"));await page.Wait(K("track-mesh-target")+".options.length===2");
                        await page.Fill(K("track-mesh-target"),variant);
                        await page.Wait(K("track-mesh")+".options.length===4");
                        await page.Fill(K("track-mesh"),"@all");
                        try{await page.Wait(Inside("!"+view+".busy&&"+view+".value?.motionMesh?.all"));}
                        catch{
                            Console.WriteLine("Group view "+await page.Eval(Inside("(()=>{let v="+view+";return [v.label.textContent,v.value?.motionMesh,v.value?.action,v.value?.rigVersion,"+root+".saved.version]})()")));
                            await page.Capture(Path.Combine(tools.Evidence,"joint-composite-failure.png"));throw;
                        }
                        await page.Fill(K("track-time"),"0.5");
                        await page.Wait(Inside("!"+view+".busy&&"+view+".value?.pose.time===.5&&"+view+".value?.motionMesh?.all"));
                        That(JsonNode.DeepEquals(await page.Eval(Inside(view+".value.motionAttachment")),midpoint),"Composite selection differs from runtime");
                        var stale=await page.Eval(Inside("call('/api/rig/preview',{id:"+J(created)+",action:'Open',time:.5,plane:'front',loop:false,motionMesh:{..."+view+".value.motionMesh,partVersion:0}}).then(()=>200,e=>e.status)"));
                        That(stale.I()==409,"Stale composite request");
                        string frame=root+".rigEditor.axisEditor?.frame";
                        string Mode(string key)=>Inside(root+".rigEditor.controls.querySelector('[data-part="+key+"]')");
                        await page.Fill(Mode("rig-joint"),"Joint2");
                        if((await page.Eval(Mode("joint-frame")+"==null"))!.GetValue<bool>())await page.Click(Mode("joint-open"));
                        await page.Fill(Mode("joint-frame"),"15");await page.Wait(Inside(frame+"?.cursor===15&&!!"+frame+"?.mesh"));
                        var projected=await page.Eval(Inside(frame+".mesh.vertices"));
                        for(int i=0;i<projected!.AsArray().Count;i++)for(int k=0;k<3;k++)
                            That(Math.Abs(projected[i]![k].D()-midpoint["vertices"]![i]![k].D())<.001,"Composite private projection mismatch");
                        // An independent track starts at the joint bind pose. Compare the
                        // edit against that frame, not the full-pose key it overrides.
                        await page.Click(Mode("joint-add"));
                        var start=await page.Eval(Inside(frame+".mesh.vertices"));
                        var x=double.Parse((await page.Eval(Mode("joint-translation-0")+".value")).S(),System.Globalization.CultureInfo.InvariantCulture);
                        await page.Fill(Mode("joint-translation-0"),(x+3).ToString(System.Globalization.CultureInfo.InvariantCulture));
                        var moved=await page.Eval(Inside(frame+".mesh.vertices"));
                        foreach(var g in midpoint["groups"]!.AsArray())
                            for(int i=g!["start"].I();i<g["start"].I()+g["count"].I();i++)
                                That(Math.Abs(moved![i]![0].D()-start![i]![0].D()-(g["joint"].S()=="Joint2"?3:0))<.001,"Parent group moved with child");
                        string projection=Inside(root+".rigEditor.controls.querySelector('canvas[data-authored-plane=front]')");
                        string pngData=(await page.Eval(projection+".toDataURL('image/png')")).S();
                        File.WriteAllBytes(Path.Combine(tools.Evidence,"joint-composite-front.png"),Convert.FromBase64String(pngData.Split(',')[1]));
                        await page.Eval(projection+".scrollIntoView({block:'center'})");
                        await page.Capture(Path.Combine(tools.Evidence,"joint-composite.png"));
                        await page.Click(Inside(root+".reset"));await page.Wait(Inside("!"+root+".dirty"));
                        await page.Fill(K("track-mesh"),"");
                        Console.WriteLine("Two Part groups, single source, confirmed Home = independent Play, private dx3 and dx0; stale scope denied");
                        await page.Click(C("undo"));await Save(state,savedRevision+3);
                        That(await Value(state)==linked,"Layer Undo");
                        layerEdits=2;
                    }
                }
                await page.Click(K("rig-pair-undo"));await Both(savedRevision+2+layerEdits);
                That(await Value(root)==saved&&await Value(drawing)==prior,"New pair Undo");
                Console.WriteLine($"Root Motion key and image r{savedRevision+1} restored together r{savedRevision+2+layerEdits}");
                if(skin&&!real&&capturedMesh==null&&(play||!fbx)){
                    await Open("Mesh",parts);
                    string partField=Page.State(parts,"document");
                    async Task Ready(){
                        await page.Wait(C("skin-joint")+"?.disabled===false&&"+C("skin-joint")+".options.length==="+(full?101:4),45);
                    }
                    await Ready();
                    var refused=await page.Eval(Inside("""
                        (async()=>{
                           const part=PART,list=await call('/api/rig/mesh-choices?source='+part);
                           const {id,hash}=list.skins.find(r=>r.id===FILE);
                           const q={part,rig:list.rigId,rigVersion:list.rigVersion,partVersion:list.motion.version,id,hash};
                           for(const patch of [{joint:'Twin'},{joint:'Joint257'},{rigVersion:0},{hash:'0'.repeat(64)},
                             {transform:{position:{x:0,y:0,z:0},rotation:{x:0,y:0,z:0},scale:{x:0,y:1,z:1}}}])
                             if(await call('/api/rig/skin-check',{...q,...patch}).then(()=>0,e=>e.status)!==409)return false;
                           return true;
                        })()
                        """.Replace("PART",J(parts)).Replace("FILE",J(obj))));
                    That(refused!.GetValue<bool>(),"Accepted an invalid attachment");
                    await page.Fill(C("model-position-x"),full?"0.25":"-0.5");
                    await page.Fill(C("model-position-y"),full?"0":"-1.4");
                    await page.Fill(C("model-rotation-z"),"30");
                    await page.Fill(C("model-scale-x"),full?"0.75":"0.5");
                    That(await Value(partField)==linked&&Frames(store).Count==11,"Placement leaked before Save");
                    await Save(partField,12);await Ready();
                    string weighted=await Value(partField);
                    async Task<JsonNode> Sample(int t)=> (await page.Eval(Inside("call('/api/rig/preview',{parts:true,id:"+J(parts)+",action:'Open',time:"+t+",plane:'front',loop:false})")))!;
                    async Task CheckPlacement(bool attached){
                        for(int t=0;t<=1;t++){
                            var shot=await Sample(t);
                            var src=poses[attached?0:2*t]["attachment"]!["vertices"]!;
                            var dst=shot["attachment"]!["vertices"]!;
                            var matrix=shot["pose"]!["joints"]!.AsArray().Single(j=>j!["id"].S()=="Joint2")!["worldMatrix"]!;
                            foreach(var v in full?new[]{0,5124}:new[]{0,1,2}){
                                double x=src[v]![0].D()*(full?.75:.5),y=src[v]![1].D(),z=src[v]![2].D();
                                double u=x*Math.Cos(Math.PI/6)-y*.5+(full?.25:-.5),b=x*.5+y*Math.Cos(Math.PI/6)+(full?0:-1.4);
                                for(int k=0;k<3;k++){
                                    double expected=attached?u*matrix[k].D()+b*matrix[k+4].D()+z*matrix[k+8].D()+matrix[k+12].D():k==0?u:k==1?b:z;
                                    That(Math.Abs(expected-dst[v]![k].D())<.0002,$"Model {attached} vertex {v}/{k} at {t}, expected {expected}, got {dst[v]![k]}");
                                }
                            }
                        }
                    }
                    await CheckPlacement(false);
                    await page.Fill(C("skin-joint"),"Joint1");await page.Fill(C("skin-joint"),"Joint2");
                    await Save(partField,13);await Ready();string attached=await Value(partField);
                    That(Parse(attached)["skin"]!["joint"].S()=="Joint2","Lost exact attachment identity");
                    if(!full)await CheckPlacement(true);
                    await page.Click(C("undo"));await Save(partField,14);await Ready();
                    That(await Value(partField)==weighted,"Expected native skin after Undo");
                    await page.Click(C("undo"));await Save(partField,15);await Ready();
                    That(await Value(partField)==attached,"Expected attachment after Redo");
                    await page.Fill(C("skin-joint"),"");await Save(partField,16);await Ready();
                    That(await Value(partField)==weighted&&await Value(root)==saved,"Detach changed transform or source");
                    if(!full){await page.Click(C("undo"));await Save(partField,17);await Ready();}
                    Console.WriteLine("Placement weighted TRS, exact joint, detach, Undo/Redo, bad scale/hash/joint/version refused");
                    if(play){
                        int rev=full?16:17;
                        await page.Wait(editor+".info.revision==="+rev);
                        await page.PointerClick(Q("#run"));
                        string next=editor+".jobs.find(j=>j.revision==="+rev+")";
                        await page.Wait(next+"?.state==='awaiting-approval'||"+next+"?.state==='failed'",120);
                        string job3=(await page.Eval(next+".id")).S();
                        var authorization=await host.Review(job3);
                        That(authorization["revision"].I()==rev&&authorization["resourceRevision"].I()==resources,"Placement approval scope");
                        await host.Command("approve "+job3+" "+authorization["approval"].S());
                        await CheckMeshPlay(host,page,job3,parts,full,rev);
                        var location=await host.Artifact(job3);
                        string[] Assemblies(string dir)=>Directory.GetFiles(dir,"*.dll",SearchOption.AllDirectories)
                            .Select(f=>Path.GetFileName(f)+"="+Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(f)))).Order().ToArray();
                        var metrics=await page.Eval(next+".diagnostics.cost");
                        var hashes=Assemblies(location);
                        That(hashes.Length>0&&hashes.SequenceEqual(Assemblies(artifact))&&
                            new[]{"compiledUnits","packs","links","contracts"}.All(k=>metrics![k].I()==0),"Placement recompiled code");
                        File.WriteAllText(Path.Combine(tools.Evidence,"joint-placement-data.json"),J(new{before=Assemblies(artifact),hashes,metrics}));
                        Console.WriteLine($"Placement r{rev}, {hashes.Length} unchanged DLLs and no compiler or linker");
                        await page.PointerClick(Q("#project-title"));
                        await page.Wait(Q("#project-menu")+".matches(':popover-open')");
                        await page.PointerClick(Q("#settings-toggle"));
                        await page.Wait("!"+Q("#settings-build")+".disabled");
                        await page.PointerClick(Q("#settings-build"));
                        await page.Wait(Q("#platform-target")+".options.length>0");
                        await page.Fill(Q("#platform-target"),OperatingSystem.IsLinux()?"linux":"windows");
                        await page.Fill(Q("#platform-mode"),"modular");
                        bool named=(await page.Eval(Q("#platform-profile")+".textContent.includes('Linux x64')"))!.GetValue<bool>();
                        if(named){
                            await page.Fill(Q("#platform-name"),"player");
                            await page.Wait(Q("#platform-start")+".disabled");
                        }
                        await page.Fill(Q("#platform-name"),"assembly");
                        await page.PointerClick(Q("#platform-start"));
                        string export=editor+".jobs.find(j=>j.kind==='export')";
                        await page.Wait(export+"?.state==='awaiting-approval'||"+export+"?.state==='failed'",120);
                        string ticket=(await page.Eval(export+".id")).S();
                        var review=await host.Review(ticket);
                        string path=review["exportPath"].S();
                        That(review["revision"].I()==rev&&review["resourceRevision"].I()==resources&&
                            !Directory.Exists(path),"Mesh export ownership or revision");
                        await host.Command("approve "+ticket+" "+review["approval"].S());
                        await page.Wait(export+".state==='completed'||"+export+".state==='failed'",180);
                        That((await page.Eval(export+".state")).S()=="completed","Mesh export failed "+host.FailureReason(ticket));
                        var package=Parse(File.ReadAllText(Path.Combine(path,"runtime-package.json")));
                        if(named){
                            string binary=Path.Combine(path,"assembly");
                            That(package["entry"]?[0]?.ToString()=="./assembly"&&package["player"]?["apphost"]?.ToString()=="linux-x64"&&
                                OperatingSystem.IsLinux()&&File.GetUnixFileMode(binary).HasFlag(UnixFileMode.UserExecute)&&
                                File.ReadAllBytes(binary).AsSpan(0,4).SequenceEqual("\u007fELF"u8),"Expected a named executable Linux apphost");
                        }
                        That(package["player"]?["routes"]?["Enter"]?.ToString()=="Enter"&&
                            package["modsEnabled"]!.GetValue<bool>()==false&&
                            File.Exists(Path.Combine(path,"player","Confectory.Player.dll"))&&
                            !Directory.EnumerateFiles(path,"*",SearchOption.AllDirectories).Any(file=>
                                Path.GetExtension(file) is ".js" or ".html" or ".celem" or ".csbody"||
                                Path.GetFileName(file) is "LocalWebProbe.dll" or "Edit.dll"),"Game player or public inventory differs");
                        Console.WriteLine($"Standalone mesh package r{rev}, approved input and data only");
                    }
                }
            }
            Same(source,original);
        }
        if(fbx&&skin){
            That(File.ReadAllBytes(modelFile).SequenceEqual(originalFbx!),"Original FBX modified");
            Console.WriteLine("Skin original FBX bytes unchanged");
        }else if(glb){
            That(real?Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(modelFile)))=="3a79dabb67bb0cd598a18d08b954d9d357c27c30672f82ef5d3f4e7fe6ca3401":File.ReadAllBytes(modelFile).SequenceEqual(GlbBytes(glbKind)),"Original GLB modified");
            Console.WriteLine(skin?"Skin original GLB bytes unchanged":"GLB unchanged, rigid OBJ world positions [1/3/5,1,5] match approved Run");
        }
        if(fbx&&!skin){
            That(File.ReadAllBytes(fbxFile).SequenceEqual(FbxBytes()),"Source changed");
            Console.WriteLine("FBX original file preserved after restart, paired Undo and independent Run");
        }
        pass(play?"UIOrder Mesh motion in detached Play":fbx&&skin?"FBX linear blend skin Save Undo restart independent Run":fbx?"FBX managed skeleton, stdio, Motion, Part and Run":skin?"GLB linear blend skin Save Undo restart independent Run":glb?"GLB skin to Rig, Motion, late Part, rigid OBJ, restart and approved Run":late?"Late Part from two-document registration, Mesh Save Undo restart Play":first?"First Rig Home without an existing asset, approved Run and Undo":"Root Rig Home creation, explicit motion and images, native edit Undo, variant and Part, restart, approved Run");
    }
}
