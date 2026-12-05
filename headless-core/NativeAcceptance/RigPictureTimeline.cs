using System.Buffers.Binary;
using System.IO.Compression;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    static byte[] PicturePng(byte r,byte g,byte b,int format=2)
    {
        using var output=new MemoryStream();output.Write(new byte[]{137,80,78,71,13,10,26,10});
        void Chunk(string kind,byte[] data)
        {
            var name=System.Text.Encoding.ASCII.GetBytes(kind);var size=new byte[4];
            BinaryPrimitives.WriteInt32BigEndian(size,data.Length);output.Write(size);output.Write(name);output.Write(data);
            uint crc=0xffffffff;
            foreach(byte value in name.Concat(data)){crc^=value;for(int i=0;i<8;i++)crc=(crc>>1)^((crc&1)!=0?0xedb88320u:0);}
            BinaryPrimitives.WriteUInt32BigEndian(size,~crc);output.Write(size);
        }
        var header=new byte[13];BinaryPrimitives.WriteInt32BigEndian(header,2);BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4),2);header[8]=(byte)(format==3?1:8);header[9]=(byte)format;
        Chunk("IHDR",header);
        if(format==3){Chunk("PLTE",[0,0,0,r,g,b]);Chunk("tRNS",[0,255]);}
        using var compressed=new MemoryStream();
        using(var z=new ZLibStream(compressed,CompressionLevel.Fastest,true))
            z.Write(format switch
            {
                2=>new byte[]{0,r,g,b,r,g,b,0,r,g,b,r,g,b},
                3=>new byte[]{0,0xc0,0,0xc0},
                // First pixel is half-alpha; second is opaque. Actual
                // Sub/Up filtered scanlines (not unfiltered samples).
                6=>new byte[]{1,r,g,b,128,0,0,0,127,2,0,0,0,127,0,0,0,0},
                _=>throw new ArgumentException("Fixture PNG format")
            });
        Chunk("IDAT",compressed.ToArray());Chunk("IEND",[]);return output.ToArray();
    }
    public async Task RigPictureTimeline()
    {
        string rigSource=Path.Combine(tools.Root,"picture-rig"),plainSource=Path.Combine(tools.Root,"picture-only"),config=Path.Combine(tools.Root,"picture-home.json");
        const string rig="Example.RigAsset::Rig",render="Example.RigAsset::Render",plain="Example.PictureOnly::Render",field="document";
        async Task<(string Store,string Approval,Dictionary<string,string> Original)> Fixture(string source,bool paired)
        {
            Directory.CreateDirectory(source);
            string sample=Path.Combine(tools.Repo,"examples","rig-lab","asset-project");
            string ns=paired?"Example.RigAsset":"Example.PictureOnly",renderId=ns+"::Render";
            if(paired)foreach(string path in Directory.GetFiles(sample).Where(path=>Path.GetExtension(path) is ".celem" or ".csbody"))
                HostTools.WriteFixture(Path.Combine(source,Path.GetFileName(path)),File.ReadAllBytes(path));
            foreach(string pack in paired?new[]{"rig-motion","render-authoring"}:new[]{"render-authoring"})
            {
                string destination=Path.Combine(source,"packs",pack);Directory.CreateDirectory(destination);
                foreach(string path in Directory.GetFiles(Path.Combine(tools.Repo,"packs",pack)).Where(path=>Path.GetExtension(path) is ".celem" or ".csbody" or ".cpack"))
                    HostTools.WriteFixture(Path.Combine(destination,Path.GetFileName(path)),File.ReadAllBytes(path));
            }
            Directory.CreateDirectory(Path.Combine(source,"target"));
            foreach(string name in new[]{"pack.cpack","portable.celem","linux.celem"})
                HostTools.WriteFixture(Path.Combine(source,"target",name),File.ReadAllBytes(Path.Combine(tools.Repo,"targets","dotnet",name)));
            if(paired)
                Write(source,"project.cproj",File.ReadAllText(Path.Combine(sample,"project.cpack")).Replace("../../../packs/","packs/",StringComparison.Ordinal)
                    .Replace("../../../targets/dotnet/","target/",StringComparison.Ordinal).Replace("target android Confectory.Build.DotNet::Portable;","",StringComparison.Ordinal));
            else
            {
                Write(source,"project.cproj",$$"""
                    project {{ns}} version "1" { standalone true; entry {{ns}}::Main;
                    registry Confectory.RenderAuthoring "packs/render-authoring/pack.cpack"; dependency Confectory.RenderAuthoring version "0.1.0";
                    registry Confectory.Build.DotNet "target/pack.cpack"; dependency Confectory.Build.DotNet version "0.1.0";
                    target portable Confectory.Build.DotNet::Portable; target linux Confectory.Build.DotNet::Linux; target windows Confectory.Build.DotNet::Portable;
                    element Render object "Render.celem"; element Main function "Main.celem"; element MainBody implementation "MainBody.celem"; }
                    """);
                string doc=J(new{schemaVersion=1,categories=new[]{new{id="Pictures",parent=(string?)null,baseActions=new[]{new{id="Flip",meaning="Two completed images"}}}},
                    @object=new{id="Art",category="Pictures",expression="Completed image frames"}});
                Write(source,"Render.celem",$"object {renderId} extends Confectory.RenderAuthoring::RenderDefinitionDocument {{ value document = {J(doc)}; }}");
                Write(source,"Main.celem",$"function {ns}::Main () -> int {{ provide {ns}::Main with {ns}::MainBody; }}");
                Write(source,"MainBody.celem",$"implementation {ns}::MainBody for {ns}::Main () -> int {{ body common \"MainBody.csbody\"; }}");
            }
            Append(source,"project.cproj",$"always {renderId};"+(paired?$" always {rig};":""));
            string bindings=File.ReadAllText(Path.Combine(tools.Repo,"examples","rig-lab","provider-bindings.txt"));
            Append(source,"Main.celem",paired?bindings:string.Join('\n',bindings.Split('\n').Where(line=>line.Contains("RenderAuthoring",StringComparison.Ordinal))));
            Append(source,"MainBody.celem","import Confectory.RenderAuthoring::Command as Command (string, string, string) -> string;");
            string sampleArgs=paired?J(new{action="Open",time=1.0,loop=false,keyPose="Opened"}):J(new{action="Flip",time=1.5,loop=false});
            Write(source,"MainBody.csbody",$$"""
                using var catalog=System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllBytes(System.IO.Path.Combine(AppContext.BaseDirectory,"public-linkage.json")));
                string doc=System.Linq.Enumerable.Single(catalog.RootElement.GetProperty("elements").EnumerateArray(),e=>e.GetProperty("id").GetString()=="{{renderId}}").GetProperty("metadataValues").GetProperty("document").GetProperty("value").GetString()!;
                Console.WriteLine("PICTURE_FRAME "+calls.Command.Invoke("picture",doc,{{J(sampleArgs)}}));return 0;
                """);
            string store=source+"-store";var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
            return(store,approval,original);
        }
        var pair=await Fixture(rigSource,true);var only=await Fixture(plainSource,false);
        File.WriteAllText(config,J(new{projects=new[]{new{id="rig",label="Rig pictures",root=rigSource,store=pair.Store,projectFile=Path.Combine(rigSource,"project.cproj"),approval=pair.Approval},
            new{id="pictures",label="Pictures only",root=plainSource,store=only.Store,projectFile=Path.Combine(plainSource,"project.cproj"),approval=only.Approval}}}));
        string redPath=Path.Combine(tools.Root,"red.png"),bluePath=Path.Combine(tools.Root,"blue.png");
        File.WriteAllBytes(redPath,PicturePng(255,0,0));File.WriteAllBytes(bluePath,PicturePng(0,0,255));
        string Inside(string project,string expression)=>"document.querySelector('iframe[data-project="+project+"]').contentWindow.eval("+J(expression)+")";
        string State(string id)=>Page.State(id,field);
        string Control(string id,string part)=>State(id)+".rigEditor.picturePanel.holder.querySelector('[data-part="+J(part)+"]')";
        string View(string id)=>State(id)+".rigEditor.views[0]";
        async Task<Page> Owner(HomeHost host)
        {
            var p=await browser.NewPage(host.Url);
            await p.Fill("document.querySelector('#home-token')",host.Token);await p.Click("document.querySelector('#home-connect')");
            await p.Wait("!document.querySelector('#catalog').hidden");return p;
        }
        async Task Open(Page p,string project)
        {
            await p.Click("document.querySelector('#project-list [data-open-project="+project+"]')");
            await p.Wait("editors.get("+J(project)+")?.ready===true");
        }
        async Task<string> Import(Page p,string project,string file,int revision)
        {
            string model="editors.get("+J(project)+")";
            if(!(await p.Eval("!!"+model+".resourceOpen"))!.GetValue<bool>())await p.Click("document.querySelector('#resource-toggle')");
            await p.Wait(model+".resources!=null");
            await p.ChooseFile("#resource-file",file);await p.Wait(model+".resourceDraft!=null");
            string id=(await p.Eval(model+".resourceDraft.id")).S();await p.Click("document.querySelector('#resource-import')");
            await p.Wait(model+".resources.revision==="+revision+"&&"+model+".resourceDraft===null");return id;
        }
        async Task OpenDoc(Page p,string project,string id)
        {
            await p.Eval(Inside(project,"openObject("+J(id)+")"));
            await p.Wait(Inside(project,State(id)+"?.rigEditor"));
        }
        async Task Sample(Page p,string project,string id,string action,double time,bool loop,string resource,string color)
        {
            string v=View(id);await p.Click(Inside(project,v+".refresh"));await p.Wait(Inside(project,v+".value"));
            await p.Eval(Inside(project,"(()=>{const v="+v+";v.loop.checked="+(loop?"true":"false")+";v.loop.onchange()})()"));
            if(action.Length>0)await p.Fill(Inside(project,v+".action"),action);
            await p.Fill(Inside(project,v+".time"),time.ToString(System.Globalization.CultureInfo.InvariantCulture));
            double expectedTime=loop&&time==2?0:time;
            await p.Wait(Inside(project,v+".value?.picture?.picture?.id==="+J(resource)+"&&("+v+".value?.pose?.time??"+v+".value?.picture?.time)==="+expectedTime.ToString(System.Globalization.CultureInfo.InvariantCulture)+"&&"+v+".imageKey?.startsWith("+J(resource+":")+")&&"+v+".image.naturalWidth===2&&!"+v+".image.hidden"),30);
            That((await p.Eval(Inside(project,"(()=>{const v="+v+",c=document.createElement('canvas');c.width=c.height=2;const g=c.getContext('2d');g.drawImage(v.image,0,0);return g.getImageData(0,0,1,1).data.join(',')==="+J(color)+"})()")))!.GetValue<bool>(),"Actual managed raster pixel differs");
        }
        string rigRed="",rigBlue="",plainRed="",plainBlue="";
        string rigFrame="",plainFrame="";
        await using(var host=await StartHome(config))
        await using(var p=await Owner(host))
        {
            foreach(var project in new[]{"rig","pictures"})
            {
                string id=project=="rig"?render:plain,preview=project=="rig"?rig:plain,action=project=="rig"?"Open":"Flip";
                await Open(p,project);string red=await Import(p,project,redPath,1),blue=await Import(p,project,bluePath,2);
                if(project=="rig"){rigRed=red;rigBlue=blue;}else{plainRed=red;plainBlue=blue;}
                await p.Click("document.querySelector('#resource-close')");await OpenDoc(p,project,id);
                await p.Click(Inside(project,Control(id,"picture-load")));
                await p.Wait(Inside(project,State(id)+".rigEditor.pictureChoices?.resources.length===2"));
                string state=State(id);
                await p.Eval(Inside(project,"window.picturePosts=[];const originalPictureFetch=window.fetch;window.fetch=(path,opts)=>{if(opts?.method==='POST')picturePosts.push({path,keys:Object.keys(JSON.parse(opts.body))});return originalPictureFetch(path,opts)}"));
                await p.Fill(Inside(project,Control(id,"picture-still")),red);
                await p.Fill(Inside(project,Control(id,"picture-action")),action);
                await p.Fill(Inside(project,Control(id,"picture-initial")),red);await p.Click(Inside(project,Control(id,"picture-add-track")));
                if(project=="pictures")
                {
                    await p.Fill(Inside(project,Control(id,"picture-initial")),blue);await p.Click(Inside(project,Control(id,"picture-add-frame")));
                }
                else
                {
                    await p.Fill(Inside(project,Control(id,"picture-frame-1")),blue);await p.Fill(Inside(project,Control(id,"picture-frame-2")),blue);
                }
                That((await p.Eval(Inside(project,state+".dirty&&picturePosts.length===0")))!.GetValue<bool>(),"Local frame edits sent proposed values");
                string draft=(await p.Eval(Inside(project,state+".input.value"))).S();
                var track=Parse(draft)["object"]!["pictureTracks"]![0]!;
                string frame=track["frames"]![1]!["id"].S();
                if(project=="rig")rigFrame=frame;else plainFrame=frame;
                // Actual draft target-only Save through the same object field.
                long offset=host.Trace is null?0:new FileInfo(host.Trace).Length;
                await p.Click(Inside(project,state+".save"));
                await p.Wait(Inside(project,state+".saved.value==="+J(draft)+"&&!"+state+".dirty"));
                That((await p.Eval(Inside(project,"picturePosts.filter(r=>r.path.endsWith('/api/propose')).every(r=>r.keys.every(k=>['id','field','version','basis'].includes(k)))")))!.GetValue<bool>(),"Frame proposal exposed picture data");
                if(host.Trace is { } trace)
                {
                    string text=System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                    string root=project=="rig"?rigSource:plainSource;
                    That(!text.Contains("execve(",StringComparison.Ordinal)&&!text.Contains("csc.dll",StringComparison.Ordinal)&&
                        !text.Contains(root+Path.DirectorySeparatorChar,StringComparison.Ordinal)&&
                        !text.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+Path.DirectorySeparatorChar,StringComparison.Ordinal)),
                        "Ordinary frame Save accessed original source, compiler or project DLL");
                }
                await OpenDoc(p,project,preview);
                await Sample(p,project,preview,action,.5,false,red,"255,0,0,255");
                await Sample(p,project,preview,action,1,false,blue,"0,0,255,255");
                string v=View(preview);
                That((await p.Eval(Inside(project,v+".value.picture.frame==="+J(frame)+(project=="rig"?"&&"+v+".value.picture.keyPose==='Opened'&&!"+v+".canvas.hidden":"&&"+v+".value.pose===null&&"+v+".canvas.hidden"))))!.GetValue<bool>(),"Exact frame/KeyPose or no-Rig boundary differs");
                if(project=="rig")That((await p.Eval(Inside(project,v+".canvas.getContext('2d').getImageData(0,0,320,220).data.some((n,i)=>i%4!==3&&n>100)")))!.GetValue<bool>(),"Rig skeleton and picture not both presented");
                await Sample(p,project,preview,action,2,false,blue,"0,0,255,255");
                await Sample(p,project,preview,action,2,true,red,"255,0,0,255");
                // Stale identity and cross-document KeyPose validation fail closed.
                var bad=Parse(draft);bad["object"]!["picture"]!["hash"]=new string('0',64);
                await p.Fill(Inside(project,state+".input"),bad.ToJsonString());await p.Click(Inside(project,state+".save"));
                await p.Wait(Inside(project,"!"+state+".pending&&"+state+".dirty"));
                That(Frames(project=="rig"?pair.Store:only.Store).Count==1,"Invalid managed picture persisted");await p.Click(Inside(project,state+".reset"));
                if(project=="rig")
                {
                    bad=Parse(draft);bad["object"]!["pictureTracks"]![0]!["frames"]![0]!["keyPose"]="Missing";
                    await p.Fill(Inside(project,state+".input"),bad.ToJsonString());await p.Click(Inside(project,state+".save"));
                    await p.Wait(Inside(project,"!"+state+".pending&&"+state+".dirty"));
                    That(Frames(pair.Store).Count==1,"Wrong KeyPose mapping persisted");await p.Click(Inside(project,state+".reset"));
                }
                // Actual owner resource mutation cannot retire a referenced picture.
                string remove=J(new{id=project,revision=2,command=Guid.NewGuid().ToString("N"),operation="remove",resource=red});
                var denied=await p.Eval("(async()=>{const r=await fetch('/home/resources/layout',{method:'POST',headers:{Authorization:'Bearer '+homeToken,'Content-Type':'application/json'},body:"+J(remove)+"});return r.status})()");
                That(denied.I()==409,"Referenced picture could be removed");
                // Unauthorized caller has no access to actual managed bytes.
                var auth=await p.Eval("(async()=>{const r=await fetch('/project/"+project+"/api/rig/picture-read',{method:'POST',headers:{'Content-Type':'application/json'},body:"+J(J(new{id=red,hash=track["frames"]![0]!["picture"]!["hash"].S()}))+"});return r.status})()");
                That(auth.I()==401||auth.I()==403,"Unauthorized managed picture read");
                await p.Click("document.querySelector('#home-button')");await p.Wait("!document.querySelector('#catalog').hidden");
            }
        }
        Same(rigSource,pair.Original);Same(plainSource,only.Original);
        await using(var host=await StartHome(config))
        await using(var p=await Owner(host))
        {
            foreach(var project in new[]{"rig","pictures"})
            {
                string preview=project=="rig"?rig:plain,action=project=="rig"?"Open":"Flip",
                    frame=project=="rig"?rigFrame:plainFrame,blue=project=="rig"?rigBlue:plainBlue;
                await Open(p,project);await OpenDoc(p,project,preview);await Sample(p,project,preview,action,1,false,blue,"0,0,255,255");
                string target=OperatingSystem.IsLinux()?"linux":"windows";
                await p.Fill("document.querySelector('#run-target')",target);await p.Click("document.querySelector('#run')");
                await p.Wait("editors.get("+J(project)+").jobs.some(j=>j.state==='awaiting-approval')",120);
                string id=(await p.Eval("editors.get("+J(project)+").jobs.find(j=>j.state==='awaiting-approval').id")).S();
                var review=await host.Review(id);That(review["revision"].I()==1,"Explicit confirmed picture revision missing");
                await host.Command("approve "+id+" "+review["approval"].S());
                string job="editors.get("+J(project)+").jobs.find(j=>j.id==="+J(id)+")";
                await p.Wait("['completed','failed','cancelled'].includes("+job+".state)",180);
                That((await p.Eval(job+".state")).S()=="completed","Native picture timeline Run failed: "+(await p.Eval(job+".message")).S());
                var artifact=await host.Artifact(id);
                var receipt=Parse(File.ReadAllText(Path.Combine(artifact,"reconstruction-receipt.json")));
                var selected=Parse(receipt["stdout"].S().Split('\n').Single(line=>line.StartsWith("PICTURE_FRAME ",StringComparison.Ordinal))[14..]);
                That(selected["frame"].S()==frame&&selected["picture"]!["id"].S()==blue,"Real pack selected different confirmed frame");
                await p.Click("document.querySelector('#home-button')");await p.Wait("!document.querySelector('#catalog').hidden");
            }
        }
        // Image-only package retains actual asset references and bytes
        // through the existing explicitly authorized export/restore.
        string package=Path.Combine(tools.Root,"picture-package"),restore=Path.Combine(tools.Root,"picture-restored");
        var exported=await tools.Probe("--export-local-editor-package",only.Store,"1","2",only.Approval,"-",package);
        var restored=await tools.Probe("--restore-local-editor-package",package,exported["digest"].S(),restore);
        await using(var host=await StartHome(restored["catalog"].S()))
        await using(var p=await Owner(host))
        {
            await Open(p,"restored");await OpenDoc(p,"restored",plain);
            await Sample(p,"restored",plain,"Flip",1,false,plainBlue,"0,0,255,255");
            That((await p.Eval(Inside("restored",View(plain)+".value.picture.frame==="+J(plainFrame))))!.GetValue<bool>(),"Restored frame identity differs");
        }
        Same(rigSource,pair.Original);Same(plainSource,only.Original);
        pass("actual managed PNG picture-only timeline without Rig and exact native KeyPose picture tracks, simultaneous real skeleton/pixels, boundary/loop sampling, local target-only Save, invalid reference/permission/deletion guards, restart, explicit native pack Run, package restore");
    }
}
