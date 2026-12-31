using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public Task MeshBind()=>MeshBindCore(false);
    public Task MultiVariant()=>MeshBindCore(true);
    public Task CreateVariant()=>MeshBindCore(true,true);
    public Task FleetMesh()=>MeshBindCore(true,true,true);
    async Task MeshBindCore(bool multi,bool declare=false,bool fleet=false)
    {
        const string id="Example.RigAsset::Parts",rig="Example.RigAsset::Rig",editor="editors.get('assembly')";
        string variant="Example.RigAsset::Variant",render="Example.RigAsset::Render";
        string second="Example.RigAsset::VariantB";
        int savedRevision=multi?7:4;
        string source=Path.Combine(tools.Root,fleet?"fleet-mesh":declare?"create-variant":multi?"multi-variant":"bind-layer"),store=source+"-store",config=source+"-home.json";
        WriteMeshFixture(source);
        foreach(var (folder,ns) in new[]{("bone-variant","BoneVariant"),("mesh-binding","MeshBinding")})
        {
            string dest=Path.Combine(source,"packs",folder);Directory.CreateDirectory(dest);
            foreach(string path in Directory.GetFiles(Path.Combine(tools.Repo,"packs",folder)).Where(path=>Path.GetExtension(path) is ".celem" or ".csbody" or ".cpack"))
                HostTools.WriteFixture(Path.Combine(dest,Path.GetFileName(path)),File.ReadAllBytes(path));
            Append(source,"project.cproj",$"""registry Confectory.{ns} "packs/{folder}/pack.cpack"; dependency Confectory.{ns} version "0.1.0";""");
        }
        Append(source,"Main.celem","use object Example.RigAsset::Parts; provide Confectory.BoneVariant::ResolveBind with Confectory.BoneVariant::ResolveBindBody; provide Confectory.MeshBinding::BindLayer with Confectory.MeshBinding::BindLayerBody;");
        Append(source,"MainBody.celem","import Confectory.MeshBinding::BindLayer as BindLayer (string,string,string,string,string,string,string) -> string;");
        if(declare){
            Append(source,"project.cproj","""element Anchor object "Anchor.celem"; always Example.RigAsset::Anchor;""");
            Write(source,"Anchor.celem","object Example.RigAsset::Anchor { }");
        }else{
            foreach(string name in multi?new[]{"Variant","VariantB"}:new[]{"Variant"}){
                Append(source,"project.cproj",$"element {name} object \"{name}.celem\"; always Example.RigAsset::{name};");
                Write(source,name+".celem",$"object Example.RigAsset::{name} extends Confectory.BoneVariant::VariantDocument {{ value document = \"\"; }}");
                Append(source,"Main.celem",$"use object Example.RigAsset::{name};");
            }
        }
        var rigPath=Path.Combine(source,"Rig.celem");
        string rigText=File.ReadAllText(rigPath);
        var model=Parse(Parse(rigText.Split("document = ")[1].Split(';')[0]).S());
        foreach(var j in model["joints"]!.AsArray())
            if(j!["id"].S() is "boom" or "tower")j["name"]="Twin";
        File.WriteAllText(rigPath,rigText.Split("document = ")[0]+"document = "+J(model.ToJsonString())+"; }");
        Append(source,"project.cproj","element Parts object \"Parts.celem\"; always Example.RigAsset::Parts;");
        Write(source,"Parts.celem","object "+id+" extends Confectory.MeshAuthoring::PartDocument { value document = "+
            J(J(new{schemaVersion=1,rig="Crane",parts=Array.Empty<string>()}))+"; }");
        Append(source,"MainBody.celem","import Confectory.RenderAuthoring::Command as Render (string,string,string) -> string; import Confectory.MeshAuthoring::Assemble as Assemble (string,string,string) -> string; import Confectory.ProjectResources::Runtime as Resource (string,string,string) -> string;");
        Write(source,"MainBody.csbody","""
            using var catalog=System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllBytes(System.IO.Path.Combine(AppContext.BaseDirectory,"public-linkage.json")));
            string Read(string id)=>System.Linq.Enumerable.Single(catalog.RootElement.GetProperty("elements").EnumerateArray(),e=>e.GetProperty("id").GetString()==id).GetProperty("metadataValues").GetProperty("document").GetProperty("value").GetString()!;
            string doc=Read("Example.RigAsset::Parts");
            var files=new System.Collections.Generic.Dictionary<string,string>();
            System.Text.Json.Nodes.JsonNode R(string owner,string action,object payload)=>System.Text.Json.Nodes.JsonNode.Parse(calls.Resource.Invoke(owner,action,System.Text.Json.JsonSerializer.Serialize(payload)))!;
            string instance=R("","open",new{})["owner"]!.ToString();
            try{
                foreach(var part in System.Text.Json.Nodes.JsonNode.Parse(doc)!["parts"]!.AsArray())
                foreach(var entry in part!["layers"]!.AsArray()){
                    var row=entry!["mesh"]!;
                    string id=row["id"]!.ToString();
                    if(files.ContainsKey(id))continue;
                    string handle=R(instance,"load",new{id,hash=row["hash"]!.ToString(),kind="mesh"})["handle"]!.ToString();
                    try{files.Add(id,System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(R(instance,"read",new{handle})["data"]!.ToString())));}
                    finally{R(instance,"release",new{handle});}
                }
                const string rig="Example.RigAsset::Rig";
                string variant=System.Text.Json.Nodes.JsonNode.Parse(doc)!["parts"]![0]!["layers"]![0]!["targetBone"]!.ToString();
                string filesJson=System.Text.Json.JsonSerializer.Serialize(files);
                string layer=System.Text.Json.Nodes.JsonNode.Parse(doc)!["parts"]![0]!["layers"]![0]!["id"]!.ToString();
                string other=System.Text.Json.Nodes.JsonNode.Parse(doc)!["parts"]![0]!["layers"]![1]!["id"]!.ToString();
                string otherTarget=System.Text.Json.Nodes.JsonNode.Parse(doc)!["parts"]![0]!["layers"]![1]!["targetBone"]!.ToString();
                string otherVariant=otherTarget==rig?variant:otherTarget;
                Console.WriteLine("BASE "+calls.BindLayer.Invoke(rig,Read(rig),otherVariant,Read(otherVariant),doc,other,filesJson));
                Console.WriteLine("BOUND "+calls.BindLayer.Invoke(rig,Read(rig),variant,Read(variant),doc,layer,filesJson));
                Console.WriteLine("ART "+Read("Example.RigAsset::Render"));
                Console.WriteLine("FRAME "+calls.Render.Invoke("picture",Read("Example.RigAsset::Render"),
                    System.Text.Json.JsonSerializer.Serialize(new{action="Open",time=.5,loop=false,keyPose="Closed"})));
                Console.WriteLine("KEY "+calls.Assemble.Invoke(doc,calls.Evaluate.Invoke(Read(rig),"Open",.5,false),filesJson));
            }finally{R(instance,"close",new{});}
            return 0;
            """);
        const string peerParts="Example.RigAsset::PeerParts",peerVariant="Example.RigAsset::PeerVariant";
        string peerDocument="";
        if(fleet){
            // Art sorts before Render. All existing edits must resolve the second pair.
            foreach(var key in new[]{"Other","Art","PeerParts","PeerVariant"}){
                Append(source,"project.cproj",$"element {key} object \"{key}.celem\"; always Example.RigAsset::{key};");
                Append(source,"Main.celem","use object Example.RigAsset::"+key+";");
            }
            var twin=model.DeepClone();
            twin["id"]="Second";
            foreach(var action in twin["actions"]!.AsArray())
                foreach(var key in action!["keyPoses"]!.AsArray())key!["transforms"]!["boom"]!["translation"]![0]=7;
            Write(source,"Other.celem","object Example.RigAsset::Other extends Confectory.RigMotion::RigDocument { value document = "+J(twin.ToJsonString())+"; }");
            Write(source,"Art.celem",File.ReadAllText(Path.Combine(source,"Render.celem")).Replace(render,"Example.RigAsset::Art",StringComparison.Ordinal).Replace("Crane","Second",StringComparison.Ordinal));
            Write(source,"PeerParts.celem","object "+peerParts+" extends Confectory.MeshAuthoring::PartDocument { value document = "+
                J(J(new{schemaVersion=1,rig="Second",parts=Array.Empty<string>()}))+"; }");
            Write(source,"PeerVariant.celem","object "+peerVariant+" extends Confectory.BoneVariant::VariantDocument { value document = "+
                J(J(new{schemaVersion=1,rigId="Second",baseBoneId="Example.RigAsset::Other",name="Rig",boneOverrides=new{} }))+"; }");
            var path=Path.Combine(source,"MainBody.csbody");
            File.WriteAllText(path,File.ReadAllText(path).Replace("Console.WriteLine(\"KEY \"", """
                string peerDoc=Read("Example.RigAsset::PeerParts");
                foreach(double moment in new[]{0.0,.5}){
                    Console.WriteLine("PEER"+(moment==0?"0 ":"1 ")+calls.Assemble.Invoke(peerDoc,calls.Evaluate.Invoke(Read("Example.RigAsset::Other"),"Open",moment,false),filesJson));
                }
                Console.WriteLine("KEY "
                """,StringComparison.Ordinal));
        }
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string collaborationOwnerHash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{projects=new[]{new{id="assembly",label="Bind",root=source,store=store+"-viewer",projectFile=Path.Combine(source,"project.cproj"),approval=digest,collaborationOwnerHash}}}));
        string fileName=Path.Combine(tools.Root,"shared.obj");
        byte[] originalBytes=System.Text.Encoding.UTF8.GetBytes("\uFEFFv 0 0 0\nv .5 0 0\nv 0 .5 0\nv 0 0 .5\nf 1 2 3\nf 1 3 4\nf 2 3 4\nf 1 4 2\n");
        File.WriteAllBytes(fileName,originalBytes);
        string Inside(string expr)=>"document.querySelector('iframe[data-project=assembly]').contentWindow.eval("+J(expr)+")";
        string field=Page.State(id,"document"),bone=Page.State(rig,"document");
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string F(string css)=>Inside(Q(css));
        string C(string key)=>F("[data-part=parts-"+key+"]");
        string K(string key)=>F("[data-part="+key+"]");
        string originalPart="",chosen="",art="",first="",obj="",png="",oldVariant="";
        // A shared host has no local Include Resources command. Exercise that
        // permission model first, then launch the owner's isolated Run host.
        string local=source+"-local.json";
        File.WriteAllText(local,J(new{projects=new[]{new{id="assembly",label="Bind",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval=digest}}}));
        string other=Page.State(second,"document"),otherDoc="";
        string v=Page.State(variant,"document"),picture=Page.State(render,"document");
        string V(string key)=>F("dialog[data-rig-variant][open] [data-part="+key+"]");
        string binding=C("target"),joint=C("joint"),geometry=C("geometry");
        JsonNode? motion=null;
        await using(var host=await StartHome(config)){
            await host.ParticipantReply("owner assembly "+secret,true);
            var invite=await host.ParticipantReply("invite assembly Reader viewer",true);
            await using(var peer=await browser.NewPage(host.Url+"project/assembly/")){
                await peer.Fill(Q("#token"),invite["invitation"].S());await peer.Click(Q("#join"));await peer.Wait("connected");
                if(declare){
                    That((await peer.Eval("call('/api/rig/variant-plan?source=Example.RigAsset::Rig',{}).then(()=>0,e=>e.status)"))!.GetValue<int>()==403,"Viewer could create");
                }else if(multi){
                    await peer.Open(second);
                    await peer.Wait(Q("[data-part=variant-edit]")+".disabled");
                    That((await peer.Eval("call('/api/rig/variant-slots?source=Example.RigAsset::Rig').then(r=>r.slots.length===0)"))!.GetValue<bool>(),"Viewer received writable slots");
                }
                That(await Api(peer,"/project/assembly/api/rig/mesh-choices?source=Example.RigAsset::Rig")==403,"Viewer inspected assets");
                That(await Api(peer,"/project/assembly/api/rig/preview",new{id=rig,action="Open",time=.5,plane="front",loop=false,
                    motionMesh=new{layer="Layer",partVersion=0,targetBone=rig,rigVersion=0}})==403,"Viewer sampled a layer");
            }
            Console.WriteLine("Viewer refused Mesh access in a separate collaboration store");
        }
        for(int step=0;step<3;step++){
            await using var host=await StartHome(local);
            await using var page=await browser.NewPage(host.Url);
            await page.Fill(Q("#home-token"),host.Token);await page.Click(Q("#home-connect"));
            await page.Wait("!"+Q("#catalog")+".hidden");await page.Click(Q("[data-open-project=assembly]"));
            await page.Wait(editor+"?.ready");
            async Task Open(string kind,string key){
                if((await page.Eval(F("#finder")+".hidden"))!.GetValue<bool>())await page.Click(F("#finder-toggle"));
                await page.Click(F("#finder-areas [data-area=visual]"));await page.Fill(F("#visual-kind"),kind);
                if(multi&&step>0&&(kind=="Bone"||kind=="BoneVariant")){
                    var entry=F("[data-visual-source='"+key+"']");
                    await page.Wait(entry+"?.querySelector('strong').textContent==='Rig'");
                    if(kind=="BoneVariant")await page.Wait(entry+".textContent.includes("+J(key)+")");
                    Console.WriteLine($"Finder name Rig → {kind} {key} after restart {step}");
                }
                await page.Click(F("[data-visual-source='"+key+"']"));
                await page.Wait(Inside(Page.State(key,"document")+"?.rigEditor"));
            }
            async Task Save(string state,int rev){
                await page.Wait(Inside(state+".dirty&&!"+state+".pending"));await page.Click(Inside(state+".save"));
                await page.Wait(Inside("!"+state+".dirty&&!"+state+".pending"));
                That(Frames(store).Count==rev,"Unexpected save scope");
            }
            async Task<string> Value(string state)=>(await page.Eval(Inside(state+".saved.value"))).S();
            async Task Load(bool empty=false){
                await page.Wait(binding+"?.options.length>0");
                await page.Eval("window.previousOption="+binding+".options[0];true");
                await page.Click(C("load"));await page.Wait(binding+"?.options.length==="+(empty?1:multi?4:3)+"&&"+binding+".options[0]!==window.previousOption");
            }
            async Task<JsonNode> Sample()=> (await page.Eval(Inside("call('/api/rig/preview',{parts:true,id:"+J(id)+",action:'Open',time:.5,plane:'front',loop:false}).then(x=>x.attachment)")))!;
            if(step==0){
                string image=Path.Combine(tools.Root,"linked.png");File.WriteAllBytes(image,PicturePng(255,0,0));
                await page.Click(Q("#resource-toggle"));await page.Wait(editor+".resources");
                async Task<string> Import(string path,int revision){
                    await page.ChooseFile("#resource-file",path);await page.Wait(editor+".resourceDraft!=null");
                    string next=(await page.Eval(editor+".resourceDraft.id")).S();
                    await page.Click(Q("#resource-import"));await page.Wait(editor+".resources.revision==="+revision+"&&!"+editor+".resourceDraft");
                    return next;
                }
                obj=await Import(fileName,1);png=await Import(image,2);await page.Click(Q("#resource-close"));
                await Open("Motion",render);
                string Pic(string name)=>Inside(picture+".rigEditor.picturePanel.holder.querySelector('[data-part=picture-"+name+"]')");
                await page.Click(Pic("load"));await page.Wait(Pic("still")+"?.options.length===2");
                await page.Fill(Pic("still"),png);await page.Fill(Pic("action"),"Open");
                await page.Fill(Pic("initial"),png);await page.Click(Pic("add-track"));await Save(picture,1);
                art=await Value(picture);
                await Open("Mesh",id);await Load(declare);
                await page.Wait((declare?"":binding+".options[2].disabled&&")+joint+".textContent.includes('Twin · boom')&&"+joint+".textContent.includes('Twin · tower')");
                await page.Fill(C("name"),"Unit");await page.Fill(C("mesh"),obj);await page.Fill(joint,"boom");
                await page.Click(C("add"));if(!declare)await page.Fill(binding,rig);await page.Fill(joint,"tower");await page.Click(C("append"));
                await page.Wait(C("layer")+".options.length===2");await Save(field,2);
                Console.WriteLine("PNG track r1 and two-layer original r2");
                originalPart=await Value(field);first=Parse(originalPart)["parts"]![0]!["id"].S();
                motion=await Sample();
                string? sourceDraft=null;
                if(declare){
                    await Open("Bone",rig);await page.Fill(K("rig-mode"),"bind");await page.Fill(K("rig-joint"),"tower");
                    await page.Fill(K("rig-bind-translation-0"),"8.5");
                    sourceDraft=(await page.Eval(Inside(bone+".input.value"))).S();
                    await page.Wait(Inside(bone+".dirty"));
                }
                async Task Create(string slot){
                    if((await page.Eval(F("#finder")+".hidden"))!.GetValue<bool>())await page.Click(F("#finder-toggle"));
                    await page.Click(F("#finder-areas [data-area=visual]"));await page.Fill(F("#visual-kind"),"Bone");
                    await page.Click(F("[data-create-variant='"+rig+"']"));
                    var select=F("dialog[data-variant-create][open] select");
                    await page.Wait(select+"?.options.length>1");
                    if(declare){
                        await page.Fill(select,"$new");await page.Fill(K("variant-new-name"),"Rig");
                        await page.Click(K("variant-start"));await page.Wait(V("variant-save")+"?.isConnected");
                        await page.Fill(V("variant-joint"),"tower");
                        return;
                    }
                    if(oldVariant!="")await page.Wait("Array.from("+select+".options).some(o=>o.value==="+J(variant)+"&&o.disabled)");
                    await page.Fill(select,slot);await page.Click(K("variant-start"));
                    await page.Wait(V("variant-name")+"?.isConnected");
                    await page.Fill(V("variant-name"),"Rig");
                    await page.Fill(V("variant-joint"),"tower");
                }
                if(multi){
                    await Create(second);await page.Fill(V("rig-bind-translation-0"),"20");await page.Click(V("variant-cancel"));
                    if(declare){
                        That(Frames(store).Count==2,"Cancelled creation wrote a frame");
                        var denied=await page.Eval(Inside("""
                        (async()=>{
                          const stale=await call('/api/rig/variant-plan?source=Example.RigAsset::Rig',{}),plan=await call('/api/rig/variant-plan?source=Example.RigAsset::Rig',{});
                          const send=p=>call('/api/rig/variant-save',{plan:p,document:'{}'}).then(()=>0,e=>e.status);
                          return [await send(stale),await send({...plan,owner:'Other'}),await send(plan)];
                        })()
                        """));
                        That(denied!.ToJsonString()=="[409,409,409]"&&Frames(store).Count==2,"Invalid creation committed "+denied);
                        Console.WriteLine("Cancelled, expired, foreign and invalid declarations kept r2");
                    }else await page.Wait(Inside("!"+other+".dirty&&!"+other+".input.value"));
                    await Create(variant);
                }else{
                    await Open("BoneVariant",variant);
                    await page.Click(K("variant-edit"));await page.Fill(V("variant-joint"),"tower");
                }
                await page.Fill(V("rig-bind-translation-0"),"2");await page.Fill(V("rig-bind-scale-0"),"2");
                async Task<string> New(int revision){
                    // Observe the exact request without replacing the response or the transport.
                    await page.Eval(Inside("""
                        (()=>{const send=window.fetch;window.fetch=function(url,options){
                          if(String(url).endsWith('/api/rig/variant-save')){
                            window.fetch=send;window.lastVariantSave=JSON.parse(options.body);
                          }
                          return send.call(this,url,options);
                        };return true})()
                        """));
                    await page.Click(V("variant-save"));
                    await page.Wait("!"+V("variant-save"),30);
                    var created=(await page.Eval(Inside("call('/api/rig/variant-slots?source=Example.RigAsset::Rig').then(d=>d.slots.map(v=>v.id))")))!.AsArray();
                    string key=created.Last().S();
                    await page.Wait(Inside(Page.State(key,"document")+"?.rigEditor"));
                    That(created.Count==revision-2&&key.StartsWith("Example.RigAsset::V")&&Frames(store).Count==revision,"Creation scope");
                    var again=await page.Eval(Inside("call('/api/rig/variant-save',window.lastVariantSave).then(()=>0,e=>e.status)"));
                    That(again.I()==409&&Frames(store).Count==revision&&
                        (await page.Eval(Inside(bone+".input.value"))).S()==sourceDraft,"Repeated Save or draft changed");
                    Console.WriteLine($"Declared r{revision} {key}, duplicate request 409, earlier Rig draft unchanged");
                    return key;
                }
                if(declare){variant=await New(3);v=Page.State(variant,"document");}
                else{await page.Click(V("variant-keep"));await Save(v,3);}
                oldVariant=await Value(v);
                if(multi){
                    await Create(second);await page.Fill(V("rig-bind-translation-0"),"7");
                    if(declare){second=await New(4);other=Page.State(second,"document");}
                    else{await page.Click(V("variant-keep"));await Save(other,4);}
                    otherDoc=await Value(other);
                    That(Parse(otherDoc)["name"].S()=="Rig"&&Parse(oldVariant)["name"].S()=="Rig"&&oldVariant!=otherDoc,"Variant identity");
                    await Load();await page.Wait("!"+binding+".options[3].disabled");
                    string undo=Inside(other+".rigEditor.panel.querySelector('[data-part=variant-undo]')");
                    await page.Click(undo);await page.Wait(Inside(other+".dirty&&!"+other+".input.value"));await Save(other,5);
                    That(await Value(v)==oldVariant&&await Value(other)=="","Wrong Undo");
                    await page.Fill(C("part"),first);await page.Fill(binding,second);await page.Fill(joint,"tower");
                    await page.Click(C("replace"));await page.Wait(geometry+".textContent.includes('변형이 변경')");
                    await page.Click(undo);await page.Wait(Inside(other+".dirty&&!!"+other+".input.value"));await Save(other,6);
                    That(await Value(other)==otherDoc&&await Value(v)==oldVariant,"Restore changed sibling");
                    Console.WriteLine("Finder create, cancel, Twin variants, stale selection, exact sibling Undo r5 and restore r6");
                }else{
                    await page.Fill(C("part"),first);await page.Fill(binding,rig);await page.Fill(joint,"boom");
                    await page.Click(C("replace"));await page.Wait(geometry+".textContent.includes('변형이 변경')");
                }
                That((await page.Eval(Inside("!"+field+".dirty")))!.GetValue<bool>(),"Stale candidate applied");
                await Load();await page.Wait("!"+binding+".options[2].disabled");await page.Fill(C("part"),first);
                await page.Fill(binding,variant);await page.Wait("!"+joint+".value");
                await page.Click(C("replace"));await page.Wait(geometry+".textContent.includes('관절을 선택')");
                await page.Fill(joint,"boom");await page.Wait(geometry+".querySelectorAll('canvas').length===4");
                await page.Click(C("revert"));await page.Wait("!"+binding+".value&&"+joint+".value==='boom'");
                await page.Fill(binding,rig);await page.Fill(joint,"boom");
                if(multi) { await page.Fill(binding,variant);await page.Fill(joint,"boom"); }
                await page.Fill(C("position-x"),".5");
                await page.Wait(geometry+".textContent.includes('[0.5, 0.2, 0]')&&"+geometry+".textContent.includes('[4, 0.2, 0]')");
                await page.Fill(binding,variant);await page.Wait("!"+joint+".value");await page.Fill(joint,"boom");
                await page.Wait(geometry+".querySelectorAll('canvas').length===4");
                string pixels="Array.from("+geometry+".querySelectorAll('canvas'),c=>c.toDataURL())";
                That((await page.Eval("((a)=>a[0]!==a[2])("+pixels+")"))!.GetValue<bool>(),"Front images identical");
                await page.Fill(K("rig-mode"),"bind");await page.Fill(K("rig-joint"),"tower");await page.Fill(K("rig-bind-translation-0"),"8.5");
                string draft=(await page.Eval(Inside(bone+".input.value"))).S();
                await page.Click(C("replace"));await page.Wait(Inside(field+".dirty"));
                if(multi){
                    string layerId=Parse(originalPart)["parts"]![0]!["layers"]![1]!["id"].S();
                    await page.Fill(C("layer"),layerId);
                    await page.Wait("Array.from("+binding+".options).filter(o=>o.textContent.startsWith('변형 · Rig · ')).length===2");
                    await page.Fill(binding,second);await page.Fill(joint,"tower");
                    await page.Wait(geometry+".textContent.includes('[6, 0.2, 0]')");
                    await page.Click(C("replace"));await page.Wait(Inside(field+".input.value.includes("+J(second)+")"));
                }
                That(Frames(store).Count==savedRevision-1&&host.Results==0&&await Value(field)==originalPart,"Preview or Apply committed");
                var refused=await page.Eval(Inside("""
                    (async()=>{
                      const d=await call('/api/rig/mesh-choices?source=Example.RigAsset::Rig'),m=d.meshes[0];
                      const mesh={id:m.id,hash:m.hash,rigVersion:d.rigVersion,partVersion:d.motion.version,variantVersion:d.boneChoices[0].version,targetBone:d.boneChoices[0].id,joint:'boom'};
                      for(const patch of [{joint:'Twin'},{variantVersion:999},{targetBone:'Other::Variant'},{hash:'0'.repeat(64)}]){
                        try{await call('/api/rig/preview',{id:d.rigId,action:'',time:0,loop:false,plane:'front',mesh:{...mesh,...patch}});return false}
                        catch(e){if(e.status!==409)return false}
                      }
                      return true;
                    })()
                    """));
                That(refused!.GetValue<bool>(),"Expected unknown name, foreign variant, stale and wrong hash refusals");
                if(fleet){
                    var isolated=await page.Eval(Inside("""
                    (async()=>{
                      const url='/api/rig/mesh-choices';
                      for(const suffix of ['','?source=Unknown::Rig','?source=Example.RigAsset::Art','?source=Example.RigAsset::PeerVariant'])
                        if(await call(url+suffix).then(()=>0,e=>e.status)!==403)return false;
                      const a=await call(url+'?source=Example.RigAsset::Parts'),b=await call(url+'?source=Example.RigAsset::PeerParts');
                      if(a.boneChoices.length!==2||b.boneChoices.length!==1||b.rigId!=='Example.RigAsset::Other'||
                         a.boneChoices.some(v=>v.source!==a.rigId)||b.boneChoices[0].source!==b.rigId)return false;
                      if(await call('/api/rig/variant-plan?source='+a.motion.id,{}).then(()=>0,e=>e.status)!==403)return false;
                      const plan=await call('/api/rig/variant-plan?source='+a.rigId,{});
                      const document=JSON.stringify({schemaVersion:1,name:'Rig',rigId:'Second',baseBoneId:b.rigId,boneOverrides:{}});
                      if(await call('/api/rig/variant-save',{plan,document}).then(()=>0,e=>e.status)!==409)return false;
                      const m=a.meshes[0],mesh={id:m.id,hash:m.hash,rigVersion:a.rigVersion,partVersion:a.motion.version,
                        joint:'boom',targetBone:b.boneChoices[0].id,variantVersion:b.boneChoices[0].version};
                      return await call('/api/rig/preview',{id:a.rigId,action:'',time:0,loop:false,plane:'front',mesh}).then(()=>0,e=>e.status)===409;
                    })()
                    """));
                    That(isolated!.GetValue<bool>()&&Frames(store).Count==6,"Foreign pair or variant accepted");
                    Console.WriteLine("Fleet missing and foreign source, cross-source declaration and bind refused");
                }
                await Save(field,savedRevision);chosen=await Value(field);
                var expected=Parse(originalPart);var row=expected["parts"]![0]!["layers"]![0]!;
                if(multi)expected["parts"]![0]!["layers"]![1]!["targetBone"]=second;
                row["targetBone"]=variant;row["transform"]=Parse(J(new{position=new{x=.5,y=0,z=0},rotation=new{x=0,y=0,z=0},scale=new{x=1,y=1,z=1}}));
                That(JsonNode.DeepEquals(Parse(chosen),expected)&&await Value(picture)==art&&await Value(v)==oldVariant&&
                    (await page.Eval(Inside(bone+".input.value"))).S()==draft,"Unrelated edit or draft lost");
                if(fleet){
                    await Open("Mesh",peerParts);
                    string state=Page.State(peerParts,"document");
                    string P(string key)=>Inside(state+".rigEditor.panel.querySelector('[data-part=parts-"+key+"]')");
                    await page.Click(P("load"));await page.Wait(P("target")+".options.length===3");
                    await page.Fill(P("name"),"Unit");await page.Fill(P("mesh"),obj);
                    await page.Fill(P("target"),peerVariant);await page.Fill(P("joint"),"boom");
                    await page.Click(P("add"));await Save(state,++savedRevision);
                    peerDocument=await Value(state);
                    That(Parse(peerDocument)["rig"].S()=="Second"&&Parse(peerDocument)["parts"]![0]!["layers"]![0]!["targetBone"].S()==peerVariant&&
                        await Value(field)==chosen&&(await page.Eval(Inside(bone+".input.value"))).S()==draft,"Crossed rig on peer save");
                    Console.WriteLine("Fleet peer Unit saved to Second only");
                }
                Console.WriteLine($"r{(fleet?savedRevision-1:savedRevision)} exact layer, two Twin joints, original .5 vs variant 4, stale/foreign refused, source draft 8.5 retained");
            }else{
                if(fleet){
                    var peer=await page.Eval(Inside("call('/api/rig/mesh-choices?source=Example.RigAsset::Other').then(d=>d.motion.layers.map(l=>l.targetBone))"));
                    That(peer!.AsArray().Single().S()==peerVariant,"Peer target lost");
                }
                await Open("Mesh",id);await Load();await page.Fill(C("part"),first);
                That(await Value(field)==(step==1?chosen:originalPart),"Restart mismatch");
                await Open("Motion",render);await Open("BoneVariant",variant);await Open("Bone",rig);
                if(multi){
                    await Open("BoneVariant",second);
                    That(await Value(other)==otherDoc,"Sibling changed across restart");
                }
                That(await Value(picture)==art&&await Value(v)==oldVariant&&JsonNode.DeepEquals(Parse(await Value(bone)),model),"Other assets changed");
                if(step==1){
                    await page.Wait(binding+".value==="+J(variant)+"&&"+joint+".value==='boom'");
                    await page.Click(C("inspect"));await page.Wait(geometry+".textContent.includes('[4, 0.2, 0]')");
                    var keyed=await Sample();
                    var layers=Parse(chosen)["parts"]![0]!["layers"]!;
                    string layerA=layers[0]!["id"].S(),layerB=layers[1]!["id"].S();
                    string view=bone+".rigEditor.views[0]",target=K("track-mesh-target"),mesh=K("track-mesh");
                    await Open("Motion",rig);
                    await page.Fill(K("rig-action"),"Open");
                    await page.Click(Inside(view+".refresh"));await page.Wait(Inside("!"+view+".busy&&"+view+".value"));
                    await page.Fill(Inside(view+".action"),"Open");await page.Fill(Inside(view+".time"),"0");
                    await page.Wait(Inside("!"+view+".busy&&"+view+".value?.pose.time===0&&"+view+".value.action==='Open'"));
                    await page.Click(K("track-mesh-load"));await page.Wait(target+".options.length===3");
                    That((await page.Eval(target+".textContent.includes("+J(variant)+")&&"+target+".textContent.includes("+J(multi?second:rig)+")"))!.GetValue<bool>(),"Motion target ID");
                    async Task Pick(string owner,string layer,string name){
                        await page.Fill(target,owner);
                        That((await page.Eval(mesh+".options.length===2&&!"+mesh+".value&&"+mesh+".options[1].value==="+J(layer)+"&&"+mesh+".textContent.includes("+J(name)+")"))!.GetValue<bool>(),"Wrong target filter");
                        await page.Fill(mesh,layer);
                        await page.Wait(Inside("!"+view+".busy&&"+view+".value?.motionMesh?.layer==="+J(layer)));
                    }
                    async Task Match(int index){
                        await page.Wait(Inside("!"+view+".busy&&"+view+".value?.pose.time===.5&&"+view+".value?.motionMesh?.layer==="+J(index==0?layerA:layerB)));
                        var expected=new JsonArray(keyed["vertices"]!.AsArray().Skip(index*4).Take(4).Select(x=>x!.DeepClone()).ToArray());
                        var actual=await page.Eval(Inside(view+".value.motionAttachment.vertices"));
                        That(JsonNode.DeepEquals(expected,actual),"Target pose mismatch "+actual+" vs "+expected);
                        await page.Wait(Inside(view+".value.picture?.picture?.id==="+J(png)+"&&!"+view+".image.hidden&&"+view+".image.naturalWidth>0"));
                        Console.WriteLine("Motion layer "+index+" .5s PNG + assembly match "+(await page.Eval(K("track-mesh-point")+".textContent")).S());
                    }
                    await Pick(variant,layerA,"boom");
                    var start=await page.Eval(Inside(view+".value.motionAttachment.vertices"));
                    await page.Fill(K("track-time"),"0.5");await Match(0);
                    That(!JsonNode.DeepEquals(start,await page.Eval(Inside(view+".value.motionAttachment.vertices"))),"Layer did not move");
                    string pixels=K("track-projection")+".toDataURL()";
                    var front=(await page.Eval(pixels)).S();
                    var frame=await page.Eval(Inside(view+".value.picture"));
                    var rejected=await page.Eval(Inside("(async()=>{const key="+view+".value.motionMesh;for(const patch of [{targetBone:"+J(multi?second:rig)+"},{variantVersion:999},{rigVersion:999},{partVersion:999},{partId:'Example.RigAsset::PeerParts'},{targetBone:null}]){try{await call('/api/rig/preview',{id:"+J(rig)+",action:'Open',time:.5,plane:'front',loop:false,motionMesh:{...key,...patch}});return false}catch(e){if(e.status!==409)return false}}return true})()"));
                    That(rejected!.GetValue<bool>(),"Stale/wrong Motion target accepted");
                    await Pick(multi?second:rig,layerB,"tower");await Match(1);
                    That((await page.Eval(pixels)).S()!=front,"Layer projections identical");
                    await page.Click(K("track-mesh-edit"));await page.Wait(C("motion-return")+".hidden===false");
                    That((await page.Eval(binding+".value")).S()==(multi?second:rig)&&(await page.Eval(joint+".value")).S()=="tower","Wrong Part location");
                    await page.Click(C("motion-return"));await page.Wait(C("motion-return")+".hidden");
                    await Match(1);
                    That((await page.Eval(target+".value")).S()==(multi?second:rig)&&(await page.Eval(mesh+".value")).S()==layerB,"Lost target on return");
                    await page.Fill(mesh,"");await page.Wait("!"+K("track-mesh-info")+".textContent");
                    await Open("Mesh",id);await page.Fill(C("part"),first);await page.Fill(C("layer"),layerA);
                    await page.Fill(binding,rig);await page.Fill(joint,"boom");await page.Click(C("replace"));
                    await page.Wait(Inside(field+".dirty"));
                    string pending=(await page.Eval(Inside(field+".input.value"))).S();
                    await Open("Motion",rig);await Pick(variant,layerA,"boom");await Match(0);
                    That(Frames(store).Count==savedRevision&&host.Results==0&&await Value(field)==chosen&&
                        (await page.Eval(Inside(field+".input.value"))).S()==pending,"Preview leaked a Part draft or wrote data");
                    Console.WriteLine("Motion stale/mismatch refused, exact Part return, clear, pending target isolated, no save/build");
                    await page.Click(Q("#include-resources"));await page.Click(Q("#run"));
                    await page.Wait(editor+".jobs.some(j=>j.state==='awaiting-approval'||j.state==='failed')",120);
                    if(!(await page.Eval(editor+".jobs.some(j=>j.state==='awaiting-approval')"))!.GetValue<bool>())
                        throw new InvalidOperationException("Preapproval failure "+await page.Eval(editor+".jobs.map(j=>j.message)"));
                    string job=(await page.Eval(editor+".jobs.find(j=>j.state==='awaiting-approval')?.id")).S();
                    var approval=await host.Review(job);
                    That(approval["revision"].I()==savedRevision&&approval["resourceRevision"].I()==2,"Wrong approval scope");
                    await host.Command("approve "+job+" "+approval["approval"].S());
                    for(int i=0;i<1800&&host.Results==0&&host.FailureReason(job)=="";i++)await Task.Delay(100);
                    That(host.Results==1,"Run failed "+host.FailureReason(job));
                    string artifact=await host.Artifact(job);
                    var output=Parse(File.ReadAllText(Path.Combine(artifact,"reconstruction-receipt.json")))["stdout"].S();
                    JsonNode Line(string label)=>Parse(output.Split('\n').Single(s=>s.StartsWith(label,StringComparison.Ordinal))[label.Length..]);
                    if(fleet){
                        foreach(int index in new[]{0,1}){
                            string preview="call('/api/rig/preview',{id:"+J(peerParts)+",parts:true,action:'Open',loop:false,plane:'front',time:"+index+"*.5}).then(x=>x.attachment)";
                            var sample=await page.Eval(Inside(preview));
                            That(JsonNode.DeepEquals(sample,Line("PEER"+index+" "))&&!JsonNode.DeepEquals(sample!["vertices"]![0],keyed["vertices"]![0]),"Fleet peer motion mismatch");
                        }
                        Console.WriteLine("Fleet approved peer geometry at 0 and .5 matches Home, distinct from original");
                    }
                    var originalBind=Line("BASE ");
                    That(originalBind["targetBone"].S()==(multi?second:rig)&&originalBind["attachment"]!["vertices"]![0]![0].D()==(multi?6:-1),"Unexpected source bind");
                    var bound=Line("BOUND ");
                    That(bound["targetBone"].S()==variant&&Math.Abs(bound["attachment"]!["vertices"]![0]![0].D()-4)<1e-6&&
                        JsonNode.DeepEquals(Line("FRAME "),frame)&&JsonNode.DeepEquals(Line("ART "),Parse(art))&&JsonNode.DeepEquals(Line("KEY "),keyed),"Approved asset mismatch");
                    Console.WriteLine($"Approved r{savedRevision} sibling x={(multi?6:-1)} and variant BindLayer x=4 despite pending original, exact PNG track and complete keyed assembly at .5 s");
                    if(declare){
                        // A pending original-bone selection must neither be saved
                        // nor affect the two confirmed variant layer bindings.
                        string priorRig=await Value(bone);
                        await page.Fill(mesh,"");
                        await page.Click(Inside(view+".refresh"));
                        await page.Wait(Inside("!"+view+".busy&&"+view+".value?.pose.time===.5&&"+view+".value.action==='Open'"));
                        await page.Fill(K("rig-key-id"),"Adjusted");await page.Click(K("rig-promote"));
                        await page.Fill(K("key-joint"),"boom");await page.Fill(K("key-translation-0"),"2.75");
                        await page.Click(F("[data-key-track=Open]"));await page.Click(F("[data-source-id='"+png+"']"));
                        await page.Click(F("[data-source-apply]"));
                        async Task ConfirmBoth(){
                            await page.Click(K("key-pair-save"));
                            await page.Wait("!"+F("[data-key-pair]")+"||"+K("key-pair-cancel")+"?.disabled===false");
                            if((await page.Eval("!!"+F("[data-key-pair]")))!.GetValue<bool>())
                                throw new InvalidOperationException("Variant pair "+(await page.Eval(F("[data-key-pair] small")+".textContent")).S());
                            savedRevision++;
                            await page.Wait(Inside(bone+".saved.revision==="+savedRevision+"&&"+picture+".saved.revision==="+savedRevision));
                            That(Frames(store).Count==savedRevision&&await Value(field)==chosen&&await Value(v)==oldVariant&&
                                await Value(other)==otherDoc&&(await page.Eval(Inside(field+".input.value"))).S()==pending,
                                "Part, variant or private selection changed");
                        }
                        await ConfirmBoth();
                        var moved=await Sample();
                        var priorVertices=keyed["vertices"]!.AsArray();var nextVertices=moved["vertices"]!.AsArray();
                        That(nextVertices.Count==8&&!JsonNode.DeepEquals(priorVertices[0],nextVertices[0])&&
                            Enumerable.Range(4,4).All(i=>JsonNode.DeepEquals(priorVertices[i],nextVertices[i])),"Wrong animated attachment scope");
                        await page.Click(K("rig-pair-undo"));await ConfirmBoth();
                        That(await Value(bone)==priorRig&&await Value(picture)==art&&JsonNode.DeepEquals(keyed,await Sample()),"Assembly restore");
                        Console.WriteLine($"Adjust r{savedRevision-1} only boom attachment moved, tower vertices unchanged, two variants and Part draft retained, exact assembly restore r{savedRevision}");
                    }
                    await page.Click(Inside(field+".reset"));await page.Wait(Inside("!"+field+".dirty"));
                    await page.Click(Inside(v+".rigEditor.panel.querySelector('[data-part=variant-undo]')"));await page.Wait(Inside(v+".dirty&&!"+v+".input.value"));
                    await page.Click(Inside(v+".save"));
                    await page.Wait(Inside(v+".state.textContent.includes('확정 Mesh')&&!"+v+".pending"));
                    That(Frames(store).Count==savedRevision&&await Value(v)==oldVariant,"Cleared referenced variant");
                    await page.Click(Inside(v+".reset"));await page.Wait(Inside("!"+v+".dirty"));
                    await page.Click(C("undo"));await Save(field,savedRevision+1);
                    await page.Wait(mesh+".disabled&&!"+mesh+".value&&!"+K("track-mesh-info")+".textContent");
                }else{
                    await Open("Motion",rig);
                    That((await page.Eval(K("track-mesh")+".disabled&&!"+K("track-mesh")+".value"))!.GetValue<bool>(),"Private selection persisted");
                    That(JsonNode.DeepEquals(motion,await Sample())&&Frames(store).Count==savedRevision+1&&host.Results==0,"Undo or keyed assembly mismatch");
                }
            }
            Same(source,original);
        }
        pass((fleet?"Fleet ":declare?"New declarations ":multi?"Multi-variant ":"")+"Home explicit Mesh target, bind comparison, exact joint and asset links, approved Run, Undo, restart");
    }
}
