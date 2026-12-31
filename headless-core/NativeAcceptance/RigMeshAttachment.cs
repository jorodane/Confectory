using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    void WriteMeshFixture(string source)
    {
        WriteRigFixture(source);
        foreach(var (folder,ns) in new[]{("mesh-authoring","MeshAuthoring"),("project-resources","ProjectResources"),("file-stream","FileStream")})
        {
            string dest=Path.Combine(source,"packs",folder);Directory.CreateDirectory(dest);
            foreach(string path in Directory.GetFiles(Path.Combine(tools.Repo,"packs",folder)).Where(path=>Path.GetExtension(path) is ".celem" or ".csbody" or ".cpack"))
                HostTools.WriteFixture(Path.Combine(dest,Path.GetFileName(path)),File.ReadAllBytes(path));
            Append(source,"project.cproj",$"registry Confectory.{ns} \"packs/{folder}/pack.cpack\"; dependency Confectory.{ns} version \"0.1.0\";");
        }
    }
    public async Task RigMeshAttachment()
    {
        string source=Path.Combine(tools.Root,"mesh-asset"),store=source+"-store",config=source+"-home.json";
        const string rig="Example.RigAsset::Rig",render="Example.RigAsset::Render";
        WriteMeshFixture(source);
        Append(source,"MainBody.celem","import Confectory.RenderAuthoring::Command as Render (string,string,string) -> string; import Confectory.MeshAuthoring::Attach as Attach (string,string,string) -> string; import Confectory.ProjectResources::Runtime as Resource (string,string,string) -> string;");
        Write(source,"MainBody.csbody","""
            using var catalog=System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllBytes(System.IO.Path.Combine(AppContext.BaseDirectory,"public-linkage.json")));
            string Read(string id)=>System.Linq.Enumerable.Single(catalog.RootElement.GetProperty("elements").EnumerateArray(),e=>e.GetProperty("id").GetString()==id).GetProperty("metadataValues").GetProperty("document").GetProperty("value").GetString()!;
            var manifest=System.Text.Json.Nodes.JsonNode.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(AppContext.BaseDirectory,"project-resources.json")))!;
            var rows=manifest["resources"]!.AsArray();
            var original=System.Linq.Enumerable.Single(rows,r=>r!["name"]!.ToString()=="part.obj")!;
            var picture=System.Text.Json.Nodes.JsonNode.Parse(Read("Example.RigAsset::Render"))!["object"]!["picture"]!;
            System.Text.Json.Nodes.JsonNode R(string owner,string action,object payload)=>System.Text.Json.Nodes.JsonNode.Parse(calls.Resource.Invoke(owner,action,System.Text.Json.JsonSerializer.Serialize(payload)))!;
            string instance=R("","open",new{})["owner"]!.ToString();
            byte[] Load(System.Text.Json.Nodes.JsonNode row,string kind){
                string handle=R(instance,"load",new{id=row["id"]!.ToString(),hash=row["hash"]!.ToString(),kind})["handle"]!.ToString();
                try{return Convert.FromBase64String(R(instance,"read",new{handle})["data"]!.ToString());}
                finally{R(instance,"release",new{handle});}
            }
            try{
                string doc=Read("Example.RigAsset::Rig");
                string obj=System.Text.Encoding.UTF8.GetString(Load(original,"mesh"));
                var png=Load(picture,"image");
                string selected=calls.Render.Invoke("picture",Read("Example.RigAsset::Render"),System.Text.Json.JsonSerializer.Serialize(new{action="Open",time=1.0,loop=false,keyPose="Opened"}));
                var frame=System.Text.Json.Nodes.JsonNode.Parse(selected)!;
                if(frame["picture"]!["id"]!.ToString()!=picture["id"]!.ToString()||frame["keyPose"]!.ToString()!="Opened")throw new ArgumentException("KeyPose mapping");
                var raster=System.Text.Json.Nodes.JsonNode.Parse(calls.Render.Invoke("raster",Convert.ToBase64String(png),System.Text.Json.JsonSerializer.Serialize(new{hash=picture["hash"]!.ToString()})))!;
                if(raster["width"]!.GetValue<int>()!=320||raster["height"]!.GetValue<int>()!=220)throw new ArgumentException("Wrong picture");
                var rgba=Convert.FromBase64String(raster["rgba"]!.ToString());
                Console.WriteLine("RGBA "+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(rgba)).ToLowerInvariant());
                foreach(double t in new double[]{0,0.5,1}){
                    string pose=calls.Evaluate.Invoke(doc,"Open",t,false);
                    Console.WriteLine("MESH "+calls.Attach.Invoke(obj,pose,"clamp"));
                }
                Console.WriteLine("SPRITE "+picture["hash"]!.ToString());
            }finally{R(instance,"close",new{});}
            return 0;
            """);
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        File.WriteAllText(config,J(new{projects=new[]{new{id="parts",label="Mesh attachment",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval=digest}}}));
        const string geometry="# joint local\nv 0 0 0\nv .55 0 0\nv 0 .25 0\nv 0 0 .42\nf 1 2 3\nf 1 3 4\nf 2 3 4\nf 1 4 2\n";
        string pfile=Path.Combine(tools.Root,"part.obj"),badfile=Path.Combine(tools.Root,"invalid.obj");
        File.WriteAllText(pfile,geometry);File.WriteAllText(badfile,geometry+"mtllib missing.mtl\n");
        const string editor="editors.get('parts')";
        string Inside(string expr)=>"document.querySelector('iframe[data-project=parts]').contentWindow.eval("+J(expr)+")";
        string state=Page.State(rig,"document"),art=Page.State(render,"document"),v=state+".rigEditor.views[0]",side=state+".rigEditor.views[1]";
        string Control(string part,string? view=null)=>Inside((view??v)+".view.querySelector('[data-part=mesh-"+part+"]')");
        async Task<Page> LoginOwner(HomeHost host)
        {
            var page=await browser.NewPage(host.Url);
            await page.Fill("document.querySelector('#home-token')",host.Token);await page.Click("document.querySelector('#home-connect')");
            await page.Wait("!document.querySelector('#catalog').hidden");
            await page.Click("document.querySelector('[data-open-project=parts]')");await page.Wait(editor+"?.ready");
            return page;
        }
        async Task Open(Page page,string id)
        {
            await page.Eval(Inside("openObject("+J(id)+")"));
            await page.Wait(Inside(Page.State(id,"document")+"?.rigEditor"));
        }
        static string Button(string id)=>"document.querySelector('#"+id+"')";
        var samples=new List<JsonNode>();string pngHash="",pngId="",rgbaHash="";
        await using(var host=await StartHome(config))
        await using(var p=await LoginOwner(host))
        {
            await p.Click(Button("resource-toggle"));await p.Wait(editor+".resources");
            async Task<string> Confirm(int revision)
            {
                await p.Wait(editor+".resourceDraft!=null");string id=(await p.Eval(editor+".resourceDraft.id")).S();
                await p.Click(Button("resource-import"));
                await p.Wait(editor+".resources.revision==="+revision+"&&!"+editor+".resourceDraft&&!"+editor+".resourceSending");
                return id;
            }
            await p.ChooseFile("#resource-file",pfile);string obj=await Confirm(1);
            await p.ChooseFile("#resource-file",badfile);string invalid=await Confirm(2);
            await p.Click(Button("resource-close"));await Open(p,rig);
            async Task Select(string view,string resource)
            {
                await p.Wait(Inside(view+".mesh"));await p.Click(Inside(view+".view.querySelector('details summary')"));
                await p.Click(Control("load",view));await p.Wait(Control("asset",view)+".options.length===3");
                await p.Fill(Control("asset",view),resource);
                await p.Fill(Control("joint-search",view),"Clam");await p.Wait(Control("joint",view)+".options.length===2&&"+Control("joint",view)+".value===''");
                await p.Fill(Control("joint",view),"clamp");
            }
            int anonymous=(await p.Eval("(async()=>{const r=await fetch('/project/parts/api/rig/mesh-choices');return r.status})()")).I();
            That(anonymous is 401 or 403,"Anonymous request could enumerate meshes");
            await Select(v,invalid);await p.Click(Inside(v+".refresh"));
            await p.Wait(Inside(v+".label.textContent.includes('OBJ')&&!"+v+".busy"));
            That((await p.Eval(Control("png")+".disabled&&"+Control("obj")+".disabled"))!.GetValue<bool>(),"Unsupported source exposed bake controls");
            await p.Fill(Control("asset"),obj);await p.Click(Inside(v+".refresh"));
            await p.Wait(Inside(v+".value?.attachment&&!"+v+".busy"));
            await p.Fill(Inside(v+".action"),"Open");
            foreach(string time in new[]{"0","0.5","1"})
            {
                await p.Fill(Inside(v+".time"),time);
                await p.Wait(Inside(v+".value?.pose?.time==="+time+"&&"+v+".value?.action==='Open'&&!"+v+".busy"));
                var pose=(await p.Eval(Inside(v+".value")))!;
                var mesh=pose["attachment"]!;samples.Add(mesh);
                var clamp=pose["pose"]!["joints"]!.AsArray().Single(x=>x!["id"].S()=="clamp")!;
                That(JsonNode.DeepEquals(mesh["vertices"]![0],clamp["worldPosition"])&&mesh["triangles"]!.AsArray().Count==4,"Missing parent transform or topology");
            }
            That(!JsonNode.DeepEquals(samples[0],samples[1])&&!JsonNode.DeepEquals(samples[1],samples[2]),"Motion did not affect the attachment");
            await Select(side,obj);await p.Click(Inside(side+".refresh"));await p.Wait(Inside(side+".value?.attachment"));
            await p.Fill(Inside(side+".action"),"Open");await p.Fill(Inside(side+".time"),"1");
            await p.Wait(Inside(side+".value?.pose?.time===1&&"+side+".value?.action==='Open'&&!"+side+".busy"));
            That(JsonNode.DeepEquals(samples[2],await p.Eval(Inside(side+".value.attachment"))),"Independent plane changed world geometry");
            // Keep a fixed camera during motion. The raised end pose extends
            // outside the first frame. Refuse a cropped bake until reframed.
            That((await p.Eval(Control("png")+".disabled"))!.GetValue<bool>(),"Clipped mesh silently baked");
            await p.Click(Control("fit"));
            await p.Wait("!"+Control("png")+".disabled");
            var images=new HashSet<string>();
            foreach(string mode in new[]{"mesh","wire","bone","both"})
            {
                await p.Fill(Control("mode"),mode);
                images.Add((await p.Eval(Inside(v+".canvas.toDataURL()"))).S());
            }
            That(images.Count==4,"Missing mesh, wire, skeleton or combined projection");
            await p.Click(Control("obj"));await p.Wait(editor+".resourceDraft?.file.name.endsWith('.obj')");
            string staged=(await p.Eval(editor+".resourceDraft.file.text()")).S();
            That(staged.Split('\n').Count(line=>line.StartsWith("v "))==4&&staged.Contains("f 1 2 3\n")&&staged.StartsWith("v "+(await p.Eval(Inside(v+".value.attachment.vertices[0].join(' ')"))).S()+"\n"),"Staged OBJ differs");
            That((await p.Eval(editor+".resources.revision")).I()==2&&Frames(store).Count==0,"Preview committed resource or project edits");
            await Confirm(3);await p.Click(Button("resource-close"));
            await p.Click(Control("png"));await p.Wait(editor+".resourceDraft?.file.name.endsWith('.png')");
            That((await p.Eval("(async()=>{const img=await createImageBitmap("+editor+".resourceDraft.file),c=document.createElement('canvas');c.width=320;c.height=220;const g=c.getContext('2d');g.drawImage(img,0,0);const data=g.getImageData(0,0,320,220).data;return data[3]===0&&data.some((n,i)=>i%4===3&&n===255)})()"))!.GetValue<bool>(),"Empty or opaque sprite");
            rgbaHash=(await p.Eval("(async()=>{const img=await createImageBitmap("+editor+".resourceDraft.file),c=document.createElement('canvas');c.width=320;c.height=220;const g=c.getContext('2d');g.drawImage(img,0,0);return resourceDigest(g.getImageData(0,0,320,220).data)})()")).S();
            pngId=await Confirm(4);pngHash=(await p.Eval(editor+".resources.items.find(i=>i.id==="+J(pngId)+").hash")).S();
            await p.Click(Button("resource-close"));
            string invalidPreview="(async()=>{const v="+v+";for(const part of [{hash:'0'.repeat(64)},{joint:'missing'},{rigVersion:999}]){try{await call('/api/rig/preview',{id:"+J(rig)+",time:1,action:'Open',plane:'front',loop:false,mesh:{...v.mesh.request(),...part}});return false}catch(e){if(!e.message.includes('OBJ'))return false}}return true})()";
            var foreign="(async()=>{const v="+v+";try{await call('/api/rig/preview',{id:'Other.RigAsset::Rig',time:1,action:'Open',plane:'front',loop:false,mesh:v.mesh.request()});return false}catch{return true}})()";
            That((await p.Eval(Inside(foreign)))!.GetValue<bool>(),"Foreign Rig ID accepted");
            That((await p.Eval(Inside(invalidPreview)))!.GetValue<bool>(),"Wrong mesh hash, joint or Rig version accepted");
            await Open(p,render);
            string Picture(string name)=>Inside(art+".rigEditor.picturePanel.holder.querySelector('[data-part=picture-"+name+"]')");
            await p.Click(Picture("load"));await p.Wait(Picture("still")+"?.options.length===2");
            await p.Fill(Picture("still"),pngId);await p.Fill(Picture("action"),"Open");
            await p.Fill(Picture("initial"),pngId);await p.Click(Picture("add-track"));await p.Wait(Inside(art+".dirty"));
            That(Frames(store).Count==0&&host.Results==0,"Staging invoked Save/Build");
            long offset=host.Trace is null?0:new FileInfo(host.Trace).Length;
            await p.Click(Inside(art+".save"));await p.Wait(Inside("!"+art+".dirty&&!"+art+".pending"));
            That(Frames(store).Count==1&&host.Results==0,"Expected one direct Render Save");
            if(host.Trace is { } trace)
            {
                string log=System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!log.Contains("execve(")&&!log.Contains("csc.dll")&&!log.Contains(source+"/")&&!log.Split('\n').Any(line=>line.Contains(".dll")&&line.Contains(tools.Root+"/")),"Save used source or compiler");
            }
        }
        Directory.Move(source,source+"-offline");
        await using(var host=await StartHome(config))
        {
            string id;JsonNode review;
            // Do not keep a renderer alive while the native compiler runs.
            // Reopen the actual Home and check the same job after approval.
            await using(var p=await LoginOwner(host))
            {
                await Open(p,rig);await p.Click(Inside(v+".refresh"));await p.Wait(Inside(v+".value&&!"+v+".busy"));
                await p.Fill(Inside(v+".action"),"Open");await p.Fill(Inside(v+".time"),"1");
                await p.Wait(Inside(v+".value?.picture?.keyPose==='Opened'&&"+v+".image.naturalWidth===320&&"+v+".image.naturalHeight===220&&!"+v+".value.attachment"));
                await p.Click(Button("include-resources"));await p.Click(Button("run"));
                await p.Wait(editor+".jobs.some(j=>j.state==='awaiting-approval')",120);
                id=(await p.Eval(editor+".jobs.find(j=>j.state==='awaiting-approval').id")).S();review=await host.Review(id);
                That(review["revision"].I()==1&&review["resourceRevision"].I()==4,"Wrong project or resource revision");
            }
            await host.Command("approve "+id+" "+review["approval"].S());string job=editor+".jobs.find(j=>j.id==="+J(id)+")";
            for(int i=0;i<1800&&host.Results==0&&host.FailureReason(id)=="";i++)await Task.Delay(100);
            That(host.Results==1,"Home Run failed "+host.FailureReason(id));
            await using var returned=await LoginOwner(host);
            await returned.Wait(job+"!=null");
            await returned.Wait("['completed','failed','cancelled'].includes("+job+".state)",180);
            That((await returned.Eval(job+".state")).S()=="completed","Pack Run failed "+(await returned.Eval(job+".message")).S());
            var artifact=await host.Artifact(id);
            string result=Parse(File.ReadAllText(Path.Combine(artifact,"reconstruction-receipt.json")))["stdout"].S();
            var results=result.Split('\n').Where(line=>line.StartsWith("MESH ")).Select(line=>Parse(line[5..])).ToArray();
            That(results.Length==3&&samples.Zip(results).All(pair=>JsonNode.DeepEquals(pair.First,pair.Second))&&result.Contains("SPRITE "+pngHash)&&result.Contains("RGBA "+rgbaHash),"Standalone mesh samples or PNG hash differed");
        }
        Same(source+"-offline",original);
        That(File.ReadAllText(pfile)==geometry&&Frames(store).Count==1,"Source mesh or project journal changed");
        pass("optional native MeshAuthoring rigid OBJ, independent orthographic views, shared pose PNG and OBJ staging, exact resource and Rig guards, offline restart, separate confirmed CLR samples and picture");
    }
}
