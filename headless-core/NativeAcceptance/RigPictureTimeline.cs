using System.Buffers.Binary;
using System.IO.Compression;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    static byte[] PicturePng(byte r,byte g,byte b,int format=2)=>EncodePng(2,2,format,format switch
            {
                2=>new byte[]{0,r,g,b,r,g,b,0,r,g,b,r,g,b},
                3=>new byte[]{0,0xc0,0,0xc0},
                // First pixel is half-alpha; second is opaque. Actual
                // Sub/Up filtered scanlines (not unfiltered samples).
                6=>new byte[]{1,r,g,b,128,0,0,0,127,2,0,0,0,127,0,0,0,0},
                _=>throw new ArgumentException("Fixture PNG format")
            },r,g,b);
    static byte[] EncodePng(int width,int height,int format,byte[] rows,byte r=0,byte g=0,byte b=0)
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
        var header=new byte[13];BinaryPrimitives.WriteInt32BigEndian(header,width);BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4),height);header[8]=(byte)(format==3?1:8);header[9]=(byte)format;
        Chunk("IHDR",header);
        if(format==3){Chunk("PLTE",[0,0,0,r,g,b]);Chunk("tRNS",[0,255]);}
        using var compressed=new MemoryStream();
        using(var z=new ZLibStream(compressed,CompressionLevel.Fastest,true))
            z.Write(rows);
        Chunk("IDAT",compressed.ToArray());Chunk("IEND",[]);return output.ToArray();
    }
    async Task<(string Store,string Approval,Dictionary<string,string> Original)> PictureFixture(string source,bool paired,bool views=false,bool verifyEnd=false,bool alias=false,bool sameNames=false,bool create=false,bool multi=false)
    {
        const string rig="Example.RigAsset::Rig";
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
        string consumer=$$"""
            using var catalog=System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllBytes(System.IO.Path.Combine(AppContext.BaseDirectory,"public-linkage.json")));
            string doc=System.Linq.Enumerable.Single(catalog.RootElement.GetProperty("elements").EnumerateArray(),e=>e.GetProperty("id").GetString()=="{{renderId}}").GetProperty("metadataValues").GetProperty("document").GetProperty("value").GetString()!;
            Console.WriteLine("PICTURE_FRAME "+calls.Command.Invoke("picture",doc,{{J(sampleArgs)}}));
            """;
        if(verifyEnd)
        {
            Append(source,"MainBody.celem","import Confectory.RigMotion::Evaluate as Evaluate (string, string, double, bool) -> string;");
            // Use the actual native consumer to resolve the KeyPose for every sample.
            string runtime=Path.Combine(tools.Repo,"examples","rig-lab","picture-runtime");
            foreach(string name in new[]{"SamplePose.celem","SamplePoseBody.celem","SamplePoseBody.csbody"})
                HostTools.WriteFixture(Path.Combine(source,name),File.ReadAllBytes(Path.Combine(runtime,name)));
            Append(source,"project.cproj","element SamplePose function \"SamplePose.celem\"; element SamplePoseBody implementation \"SamplePoseBody.celem\";");
            Append(source,"MainBody.celem","import Example.RigAsset::SamplePose as SamplePose (string, string, double) -> string;");
            consumer+="\n"+"""
                string motion=System.Linq.Enumerable.Single(catalog.RootElement.GetProperty("elements").EnumerateArray(),e=>e.GetProperty("id").GetString()=="Example.RigAsset::Rig").GetProperty("metadataValues").GetProperty("document").GetProperty("value").GetString()!;
                foreach(double t in new double[]{0.75,2,2.25,2.5}){
                    string output=calls.Evaluate.Invoke(motion,"Open",t,true);
                    Console.WriteLine("MOTION_SAMPLE "+output);
                    var sample=System.Text.Json.Nodes.JsonNode.Parse(calls.SamplePose.Invoke(motion,"Open",t))!;
                    string argsText=System.Text.Json.JsonSerializer.Serialize(new{action="Open",time=sample["time"]!.GetValue<double>(),loop=true,keyPose=sample["keyPose"]!.ToString()});
                    Console.WriteLine("MOTION_FRAME "+calls.Command.Invoke("picture",doc,argsText));
                }
                """;
        }
        if(sameNames){
            var path=Path.Combine(source,"Rig.celem");
            var model=Parse(Parse(File.ReadAllText(path).Split("document = ")[1].Split(';')[0]).S());
            foreach(var j in model["joints"]!.AsArray())if(j!["id"].S() is "tower" or "boom")j["name"]="Twin";
            File.WriteAllText(path,"object "+rig+" extends Confectory.RigMotion::RigDocument { value document = "+J(model.ToJsonString())+"; }");
        }
        if(alias){
            var path=Path.Combine(source,"Render.celem");
            var model=Parse(Parse(File.ReadAllText(path).Split("document = ")[1].Split(';')[0]).S());
            var rows=model["categories"]![1]!["actions"]!.AsArray();
            var twin=rows[0]!.DeepClone();twin["id"]="Twin";rows.Add(twin);
            File.WriteAllText(path,"object "+renderId+" extends Confectory.RenderAuthoring::RenderDefinitionDocument { value document = "+J(model.ToJsonString())+"; }");
            consumer=consumer.Replace("0.75,2,2.25,2.5","0.25,0.5,0.75,1",StringComparison.Ordinal)
                .Replace("string argsText=","foreach(string action in new[]{\"Open\",\"Twin\"}){string argsText=",StringComparison.Ordinal)
                .Replace("new{action=\"Open\",time=sample","new{action,time=sample",StringComparison.Ordinal)
                .Replace("doc,argsText));","doc,argsText));}",StringComparison.Ordinal);
        }
        if(multi){
            // The first render in ordinal order belongs to the other Rig.
            // Identical descriptions, Action/key identities and joint labels.
            Append(source,"project.cproj","element Other object \"Other.celem\"; element Art object \"Art.celem\"; always Example.RigAsset::Other; always Example.RigAsset::Art;");
            string originalRig=File.ReadAllText(Path.Combine(source,"Rig.celem")).Replace("{ value document","{ description \"Twin\"; value document",StringComparison.Ordinal);
            File.WriteAllText(Path.Combine(source,"Rig.celem"),originalRig);
            var other=Parse(Parse(originalRig.Split("document = ")[1].Split(';')[0]).S());
            other["id"]="Second";
            foreach(var action in other["actions"]!.AsArray())
                foreach(var key in action!["keyPoses"]!.AsArray())key!["transforms"]!["boom"]!["translation"]![0]=7;
            Write(source,"Other.celem","object Example.RigAsset::Other extends Confectory.RigMotion::RigDocument { description \"Twin\"; value document = "+J(other.ToJsonString())+"; }");
            Write(source,"Art.celem",File.ReadAllText(Path.Combine(source,"Render.celem")).Replace(renderId,ns+"::Art",StringComparison.Ordinal).Replace("Crane","Second",StringComparison.Ordinal));
            consumer+="\n"+"""
                string untouched=System.Linq.Enumerable.Single(catalog.RootElement.GetProperty("elements").EnumerateArray(),e=>e.GetProperty("id").GetString()=="Example.RigAsset::Other").GetProperty("metadataValues").GetProperty("document").GetProperty("value").GetString()!;
                Console.WriteLine("OTHER_RIG "+calls.Evaluate.Invoke(untouched,"Open",0,false));
                """;
        }
        if(create){
            // The synthetic consumer explicitly addresses the new Action.
            // Sample the non-looping end in both the pose and frame evaluator.
            var body=Path.Combine(source,"SamplePoseBody.csbody");
            File.WriteAllText(body,File.ReadAllText(body).Replace("loop=true","loop=false",StringComparison.Ordinal));
            consumer=consumer.Replace("0.75,2,2.25,2.5","0,0.5,1,1.5,2",StringComparison.Ordinal)
                .Replace("motion,\"Open\",t","motion,\"Rise\",t",StringComparison.Ordinal)
                .Replace("t,true);","t,false);",StringComparison.Ordinal)
                .Replace("new{action=\"Open\",time=sample","new{action=\"Rise\",time=sample",StringComparison.Ordinal)
                .Replace("loop=true,keyPose=","loop=false,keyPose=",StringComparison.Ordinal);
        }
        Write(source,"MainBody.csbody",consumer+"\nreturn 0;");
        if(views)foreach(string name in new[]{"Card","Table"})
        {
            Append(source,"project.cproj",$"element {name} view \"{name}.celem\";");
            Write(source,name+".celem",$"view {ns}::{name} {{ use object {renderId}; value editorName = {J(name)}; value editorWindow = {J("element-view-"+name.ToLowerInvariant())}; }}");
        }
        string store=source+"-store";var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        return(store,approval,original);
    }
    public async Task RigPictureTimeline()
    {
        string rigSource=Path.Combine(tools.Root,"picture-rig"),plainSource=Path.Combine(tools.Root,"picture-only"),config=Path.Combine(tools.Root,"picture-home.json");
        const string rig="Example.RigAsset::Rig",render="Example.RigAsset::Render",plain="Example.PictureOnly::Render",field="document";
        var pair=await PictureFixture(rigSource,true,verifyEnd:true);var only=await PictureFixture(plainSource,false);
        File.WriteAllText(config,J(new{projects=new[]{new{id="rig",label="Rig pictures",root=rigSource,store=pair.Store,projectFile=Path.Combine(rigSource,"project.cproj"),approval=pair.Approval},
            new{id="pictures",label="Pictures only",root=plainSource,store=only.Store,projectFile=Path.Combine(plainSource,"project.cproj"),approval=only.Approval}}}));
        string greenPath=Path.Combine(tools.Root,"reference.png");File.WriteAllBytes(greenPath,PicturePng(0,255,0));
        string redPath=Path.Combine(tools.Root,"red.png"),bluePath=Path.Combine(tools.Root,"blue.png");
        File.WriteAllBytes(redPath,PicturePng(255,0,0));File.WriteAllBytes(bluePath,PicturePng(0,0,255));
        string Inside(string project,string expression)=>"document.querySelector('iframe[data-project="+project+"]').contentWindow.eval("+J(expression)+")";
        string State(string id)=>Page.State(id,field);
        string Control(string id,string part)=>State(id)+".rigEditor.picturePanel.holder.querySelector('[data-part="+J(part)+"]')";
        string View(string id)=>State(id)+".rigEditor.views[0]";
        async Task<Page> Owner(HomeHost host)
        {
            var p=await browser.NewPage(host.Url);
            await p.Viewport(1440,1000);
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
        string RigControl(string key)=>Inside("rig",State(rig)+".rigEditor.panel.querySelector('[data-part="+key+"]')");
        string length=RigControl("rig-playback-seconds"),endInfo=RigControl("rig-playback-info");
        string rigState=Inside("rig",State(rig)),rv=Inside("rig",View(rig));
        string originalRig="",longRig="",lastFrame="";
        JsonNode? middle=null,finalJoints=null;
        async Task SaveMotion(Page page,string expected,int count)
        {
            await page.Click(rigState+".save");
            await page.Wait(rigState+".saved.value==="+J(expected)+"&&!"+rigState+".dirty&&!"+rigState+".pending");
            That(Frames(pair.Store).Count==count,"Playback duration save was not atomic");
        }
        async Task Held(Page page)
        {
            await Sample(page,"rig",rig,"Open",2.25,true,rigBlue,"0,0,255,255");
            await page.Wait(rv+".value.pose.duration===2.5&&"+rv+".value.keyPose==='ClosedAgain'&&"+rv+".value.picture.frame==="+J(lastFrame));
            That(JsonNode.DeepEquals(finalJoints,await page.Eval(rv+".value.pose.joints")),"Final pose or direction changed in held interval");
        }
        await using(var host=await StartHome(config))
        await using(var p=await Owner(host))
        {
            foreach(var project in new[]{"rig","pictures"})
            {
                string id=project=="rig"?render:plain,preview=project=="rig"?rig:plain,action=project=="rig"?"Open":"Flip";
                await Open(p,project);string red=await Import(p,project,redPath,1),blue=await Import(p,project,bluePath,2);
                string reference=project=="rig"?await Import(p,project,greenPath,3):"";
                if(project=="rig"){rigRed=red;rigBlue=blue;}else{plainRed=red;plainBlue=blue;}
                await p.Click("document.querySelector('#resource-close')");
                string Query(string css)=>Inside(project,"document.querySelector("+J(css)+")");
                if((await p.Eval(Query("#finder")+".hidden"))!.GetValue<bool>())await p.Click(Query("#finder-toggle"));
                await p.Click(Query("#finder-areas [data-area=visual]"));
                await p.Fill(Query("#visual-kind"),"Motion");
                await p.Click(Query("[data-visual-source='"+id+"']"));
                await p.Wait(Inside(project,"document.activeElement.dataset.part==='picture-load'"));
                string state=State(id);
                string Concept(string key)=>Inside(project,state+".rigEditor.panel.querySelector('[data-part=concept-"+key+"]')");
                await p.Click(Concept("pictures"));
                await p.Wait(Inside(project,state+".rigEditor.pictureChoices?.resources.length==="+(project=="rig"?3:2)));
                if(project=="rig")
                {
                    await p.Fill(Concept("reference"),reference);
                    await p.Wait(Concept("preview")+".naturalWidth===2&&!"+Concept("preview")+".hidden");
                    That((await p.Eval(Inside(project,"!"+state+".dirty&&"+state+".input.value==="+state+".saved.value")))!.GetValue<bool>(),
                        "Private reference selection affected the native draft");
                }
                else That((await p.Eval(Concept("motion")+".hidden&&"+Concept("parts")+".hidden"))!.GetValue<bool>(),"Rigless project exposed unrelated routes");
                await p.Eval(Inside(project,"window.picturePosts=[];const originalPictureFetch=window.fetch;window.fetch=(path,opts)=>{if(opts?.method==='POST')picturePosts.push({path,keys:Object.keys(JSON.parse(opts.body))});return originalPictureFetch(path,opts)}"));
                await p.Fill(Inside(project,Control(id,"picture-still")),red);
                await p.Fill(Inside(project,Control(id,"picture-action")),action);
                await p.Wait(Inside(project,Control(id,"picture-motion-owner")+".textContent.includes("+J(project=="rig"?" / Open":"대상 뼈대 없음")+")"));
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
                if(project=="rig")That(!draft.Contains(reference,StringComparison.Ordinal),"Reference image leaked into project data");
                else That(Parse(draft)["object"]!["concept"] is null,"Finished pictures forced Concept authoring");
                var track=Parse(draft)["object"]!["pictureTracks"]![0]!;
                string frame=track["frames"]![1]!["id"].S();
                if(project=="rig")rigFrame=frame;else plainFrame=frame;
                if(project=="rig")
                {
                    string link=Inside(project,state+".rigEditor.panel.querySelector('[data-picture-frame="+J(frame)+"] [data-part=picture-pose]')");
                    string rigPanel=State(rig)+".rigEditor.panel";
                    await p.Click(link);
                    await p.Wait(Inside(project,"document.activeElement.dataset.part==='rig-pose'&&document.activeElement.value==='Opened'&&"+rigPanel+".querySelector('[data-part=rig-action]').value==='Open'"));
                    // Rebuild the origin controls; the return must resolve by frame ID.
                    await p.Fill(Inside(project,Control(id,"picture-action")),"Idle");
                    await p.Click(Inside(project,rigPanel+".querySelector('[data-part=picture-return]')"));
                    await p.Wait(Inside(project,"document.activeElement.dataset.frameId==="+J(frame)+"&&document.activeElement.value==="+J(blue)));
                    That((await p.Eval(Inside(project,state+".input.value"))).S()==draft&&
                        (await p.Eval(Inside(project,"!"+State(rig)+".dirty&&!picturePosts.some(r=>r.path.endsWith('/api/propose'))")))!.GetValue<bool>(),"Source navigation wrote a draft");
                    Console.WriteLine("Home unsaved picture frame → paired Motion/Open/Opened → same private frame ID and image after changing track. No proposal.");
                    await p.Capture(Path.Combine(tools.Evidence,"motion-picture-return.png"));
                }
                else That((await p.Eval(Inside(project,"!"+state+".rigEditor.panel.querySelector('[data-part=picture-pose]')")))!.GetValue<bool>(),"Unpaired pictures acquired a rig shortcut");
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
                That((await p.Eval(Inside(project,"!"+State(preview)+".saved.meshAssets&&!"+View(preview)+".mesh")))!.GetValue<bool>(),"Mesh tools appeared without the optional dependency");
                That((await p.Eval(Inside(project,"(async()=>{try{await call('/api/rig/mesh-choices');return false}catch(e){return e.message.includes('403')}})()")))!.GetValue<bool>(),"Mesh enumeration allowed without the pack");
                await Sample(p,project,preview,action,.5,false,red,"255,0,0,255");
                if(project=="rig")
                {
                    string promotion=State(preview)+".rigEditor.panel.querySelector('[data-part=rig-";
                    await p.Fill(Inside(project,promotion+"key-id]')"),"Unmapped");
                    await p.Click(Inside(project,promotion+"promote]')"));
                    That((await p.Eval(Inside(project,"!"+State(preview)+".dirty&&"+State(preview)+".rigEditor.keyStatus.textContent.includes('그림 트랙')")))!.GetValue<bool>(),
                        "A directly mapped picture track allowed an unassigned key");
                    await p.Click(Query("[data-part=key-pair-cancel]"));
                }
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
                string remove=J(new{id=project,revision=project=="rig"?3:2,command=Guid.NewGuid().ToString("N"),operation="remove",resource=red});
                var denied=await p.Eval("(async()=>{const r=await fetch('/home/resources/layout',{method:'POST',headers:{Authorization:'Bearer '+homeToken,'Content-Type':'application/json'},body:"+J(remove)+"});return r.status})()");
                That(denied.I()==409,"Referenced picture could be removed");
                if(project=="rig")
                {
                    await p.Eval(Inside(project,"hideRow("+state+".row)"));await OpenDoc(p,project,id);
                    That((await p.Eval(Concept("reference")+".value===''&&!"+Concept("preview")+".hasAttribute('src')"))!.GetValue<bool>(),"Closed reference kept image");
                    string unused=J(new{id=project,revision=3,command=Guid.NewGuid().ToString("N"),operation="remove",resource=reference});
                    var retired=await p.Eval("(async()=>{const r=await fetch('/home/resources/layout',{method:'POST',headers:{Authorization:'Bearer '+homeToken,'Content-Type':'application/json'},body:"+J(unused)+"});return r.ok})()");
                    That(retired!.GetValue<bool>()&&Frames(pair.Store).Count==1,"Reference-only image created a project dependency");
                }
                if(project=="rig"){
                    await p.Click(Query("[data-visual-source='"+rig+"']"));
                    await p.Wait(Inside(project,"document.activeElement.dataset.part==='rig-action'"));
                    await p.Fill(RigControl("rig-action"),"Open");
                    await p.Wait(length+".value==='2'&&!"+length+".disabled");
                    originalRig=(await p.Eval(rigState+".input.value")).S();
                    lastFrame=track["frames"]![2]!["id"].S();
                    await Sample(p,project,rig,"Open",.75,false,red,"255,0,0,255");
                    middle=(await p.Eval(rv+".value.pose.joints"))!.DeepClone();
                    await Sample(p,project,rig,"Open",2,false,blue,"0,0,255,255");
                    finalJoints=(await p.Eval(rv+".value.pose.joints"))!.DeepClone();
                    await p.Fill(length,"1.75");
                    await p.Wait(endInfo+".textContent.includes('짧게')&&"+length+".value==='2'&&!"+rigState+".dirty");
                    await p.Fill(length,"601");await p.Wait(endInfo+".textContent.includes('600초')");
                    That((await p.Eval(rigState+".input.value")).S()==originalRig,"Invalid trim changed authored bytes");
                    var invalid=Parse(originalRig);invalid["actions"]![1]!["duration"]=1.75;
                    await p.Fill(rigState+".input",invalid.ToJsonString());await p.Click(rigState+".save");
                    await p.Wait("!"+rigState+".pending&&"+rigState+".dirty");
                    That(Frames(pair.Store).Count==1,"Native commit allowed playback end before last key");
                    await p.Click(rigState+".reset");await p.Wait("!"+rigState+".dirty");
                    await p.Fill(length,"3");
                    string privateRig=(await p.Eval(rigState+".input.value")).S();
                    string M(string part)=>RigControl("motion-"+part);
                    string pick=M("target-pick"),joint=M("target-joint"),summary=M("file")+".closest('details').querySelector('summary')";
                    await p.Fill(RigControl("rig-joint"),"boom");
                    await p.Fill(RigControl("rig-pose"),"Opened");
                    await p.Click(M("target"));await p.Wait(pick+"?.dataset.owner==="+J(rig)+"&&"+M("target-status")+".textContent.includes('그림 키')");
                    await p.Fill(joint,"tower");
                    await p.Click(M("target-cancel"));
                    await p.Wait("!"+pick+"&&"+RigControl("rig-joint")+".value==='boom'&&"+rigState+".input.value==="+J(privateRig));
                    await p.Click(M("target"));await p.Wait(joint+"?.value==='boom'");
                    await p.Fill(joint,"tower");
                    await p.Eval(joint+".scrollIntoView({block:'center'})");
                    await p.Capture(Path.Combine(tools.Evidence,"motion-owner.png"));
                    await p.Click(pick);
                    await p.Wait(RigControl("rig-mode")+".value==='bind'&&"+RigControl("rig-joint")+".value==='tower'");
                    await p.Click(M("target-return"));
                    await p.Wait(RigControl("rig-mode")+".value==='key'&&"+RigControl("rig-pose")+".value==='Opened'&&"+RigControl("rig-joint")+".value==='boom'");
                    That((await p.Eval(rigState+".input.value")).S()==privateRig&&Frames(pair.Store).Count==1,"Owner navigation altered the existing motion draft");
                    await p.Click(summary);
                    async Task Load(JsonNode doc){
                        var path=Path.Combine(tools.Root,"candidate-motion.json");
                        File.WriteAllText(path,doc.ToJsonString());
                        await p.ChooseFileInFrame(M("file"),path,()=>p.Click(M("file")));
                    }
                    var candidate=Parse(originalRig);candidate["id"]="OtherCrane";
                    await Load(candidate);await p.Wait(M("status")+".textContent.includes('RigMotion v1')&&"+M("apply")+".disabled");
                    candidate=Parse(originalRig);
                    var open=candidate["actions"]![1]!;
                    open["keyPoses"]![2]!["id"]="ForeignEnd";open["deltas"]![1]!["to"]="ForeignEnd";
                    await Load(candidate);await p.Fill(M("action"),"Open");await p.Click(M("apply"));
                    await p.Wait(M("status")+".textContent.includes('그림 트랙')");
                    That((await p.Eval(rigState+".input.value")).S()==privateRig,"Mismatched picture keys overwrote local edits");
                    await p.Click(M("cancel"));await p.Wait(M("apply")+".disabled&&"+rigState+".input.value==="+J(privateRig));
                    await p.Click(summary);
                    candidate=Parse(originalRig);candidate["actions"]![1]!["duration"]=2.5;
                    await Load(candidate);await p.Fill(M("action"),"Open");
                    await p.Fill(length,"3.25");await p.Wait(M("status")+".textContent.includes('바뀌')&&"+M("apply")+".disabled");
                    await p.Wait(length+".value==='3.25'&&"+rigState+".dirty");
                    await Load(candidate);await p.Fill(M("action"),"Open");
                    await p.Click(M("apply"));await p.Wait(length+".value==='2.5'&&"+rigState+".dirty");
                    Console.WriteLine("Home target verified by document and Rig ID. Cancel and tower bind return to Open/Opened/boom kept private 3 s. Foreign owner, renamed linked end key and stale import blocked. Explicit matching action applied locally.");
                    var expected=Parse(originalRig);expected["actions"]![1]!["duration"]=2.5;
                    That(JsonNode.DeepEquals(expected,Parse((await p.Eval(rigState+".input.value")).S())),"Length edit retimed a key or altered another field");
                    await p.Fill(RigControl("rig-joint"),"boom");
                    await p.Wait(RigControl("rig-joint-name")+".value==='boom'");
                    await p.Fill(RigControl("rig-joint-name"),"붐 🎯");
                    expected["joints"]!.AsArray().Single(j=>j!["id"].S()=="boom")!["name"]="붐 🎯";
                    longRig=(await p.Eval(rigState+".input.value")).S();
                    That(JsonNode.DeepEquals(expected,Parse(longRig)),"Length edit retimed a key or altered another field");
                    await p.Fill(RigControl("rig-duration"),"2");
                    await p.Wait(RigControl("rig-duration-note")+".textContent.includes('넘습니다')&&"+RigControl("rig-duration")+".getAttribute('aria-invalid')==='true'");
                    await p.Eval(RigControl("rig-duration")+".focus()");await p.Escape();
                    await p.Wait(RigControl("rig-duration")+".value==='1'&&!"+RigControl("rig-duration")+".hasAttribute('aria-invalid')");
                    That((await p.Eval(rigState+".input.value")).S()==longRig,"Delta overrun altered length draft");
                    await Sample(p,project,rig,"Open",2,true,red,"255,0,0,255");
                    await p.Wait(rv+".value.pose.duration===2&&"+length+".value==='2.5'");
                    That(Frames(pair.Store).Count==1,"Preview saved duration");
                    await SaveMotion(p,longRig,2);
                    await Sample(p,project,rig,"Open",.75,false,red,"255,0,0,255");
                    await p.Wait(rv+".value.pose.duration===2.5");
                    That(JsonNode.DeepEquals(middle,await p.Eval(rv+".value.pose.joints")),"Bezier interpolation changed before the last key");
                    await Held(p);
                    await CheckRigTime(p,RigControl("track-time"),2.5,2.25,("Closed",0),("Opened",1),("ClosedAgain",2));
                    await p.Fill(RigControl("track-zoom"),"4");
                    await CheckRigTime(p,RigControl("track-time"),2.5,2.25,("Closed",0),("Opened",1),("ClosedAgain",2));
                    await p.Wait(RigControl("track-sample")+".textContent.includes('마지막 자세 유지')&&"+RigControl("track-edit-key")+".disabled");
                    await p.Eval(RigControl("track-time")+".scrollIntoView({block:'center'})");
                    await p.Capture(Path.Combine(tools.Evidence,"motion-held.png"));
                    await p.Fill(RigControl("track-seconds"),"2.5");
                    await p.Wait(rv+".value.pose.time===2.5&&"+rv+".value.picture.frame==="+J(lastFrame));
                    await p.Fill(Inside(project,View(rig)+".time"),"2.5");
                    await p.Wait(rv+".value.pose.time===0&&"+rv+".value.picture.picture.id==="+J(red));
                    await p.Fill(length,"2");await p.Wait(rigState+".dirty");
                    await p.Fill(RigControl("rig-joint-name"),"boom");
                    That(JsonNode.DeepEquals(Parse(originalRig),Parse((await p.Eval(rigState+".input.value")).S())),"Length reset rewrote keys");
                    await p.Click(rigState+".reset");await p.Wait(length+".value==='2.5'");
                    await p.Eval(length+".scrollIntoView({block:'center'})");
                    await p.Wait("((e)=>{const r=e.getBoundingClientRect();return e.ownerDocument.elementFromPoint(r.x+r.width/2,r.y+r.height/2)===e})("+length+")");
                    await p.Capture(Path.Combine(tools.Evidence,"motion-length.png"));
                    That((await p.Eval(Inside(project,state+".saved.value"))).S()==draft&&Frames(pair.Store).Count==2,"Picture bindings or revision changed");
                    Console.WriteLine("Home Open 2 → 3 → 2.5 s. 1.75, 601, delta overflow and incomplete end rejected. Full Rig diff only duration + boom label, render byte-identical. Held final blue frame and joint matrices at 2.25, loop wraps at 2.5.");
                }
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
                if(project=="rig"){
                    await p.Fill(RigControl("rig-action"),"Open");await p.Wait(length+".value==='2.5'");
                    await Held(p);
                    await p.Fill(RigControl("rig-joint"),"boom");
                    await p.Wait(RigControl("rig-joint-name")+".value==='붐 🎯'");
                    await p.Click(RigControl("motion-target"));
                    await p.Wait(RigControl("motion-target-joint")+"?.selectedOptions[0].textContent.includes('붐 🎯 · boom')");
                    await p.Capture(Path.Combine(tools.Evidence,"label-restart.png"));
                    await p.Wait(RigControl("motion-target-pick")+"?.dataset.owner==="+J(rig)+"&&"+RigControl("motion-target-status")+".textContent.includes('그림 키')");
                    await p.Click(RigControl("motion-target-cancel"));
                    await p.Fill(RigControl("rig-joint-name"),"개인 초안");
                    await p.Fill(length,"3.5"); // Must not enter the approved snapshot.
                }
                string target=OperatingSystem.IsLinux()?"linux":"windows";
                await p.Fill("document.querySelector('#run-target')",target);await p.Click("document.querySelector('#run')");
                await p.Wait("editors.get("+J(project)+").jobs.some(j=>j.state==='awaiting-approval')",120);
                string id=(await p.Eval("editors.get("+J(project)+").jobs.find(j=>j.state==='awaiting-approval').id")).S();
                var review=await host.Review(id);That(review["revision"].I()==(project=="rig"?2:1),"Explicit confirmed picture revision missing");
                await host.Command("approve "+id+" "+review["approval"].S());
                string job="editors.get("+J(project)+").jobs.find(j=>j.id==="+J(id)+")";
                await p.Wait("['completed','failed','cancelled'].includes("+job+".state)",180);
                That((await p.Eval(job+".state")).S()=="completed","Native picture timeline Run failed: "+(await p.Eval(job+".message")).S());
                var artifact=await host.Artifact(id);
                var receipt=Parse(File.ReadAllText(Path.Combine(artifact,"reconstruction-receipt.json")));
                var selected=Parse(receipt["stdout"].S().Split('\n').Single(line=>line.StartsWith("PICTURE_FRAME ",StringComparison.Ordinal))[14..]);
                That(selected["frame"].S()==frame&&selected["picture"]!["id"].S()==blue,"Real pack selected different confirmed frame");
                if(project=="rig"){
                    var samples=receipt["stdout"].S().Split('\n').Where(x=>x.StartsWith("MOTION_SAMPLE ",StringComparison.Ordinal)).Select(x=>Parse(x[14..])).ToArray();
                    var frames=receipt["stdout"].S().Split('\n').Where(x=>x.StartsWith("MOTION_FRAME ",StringComparison.Ordinal)).Select(x=>Parse(x[13..])).ToArray();
                    That(frames.Length==4&&frames[1]["frame"].S()==lastFrame&&frames[2]["frame"].S()==lastFrame&&
                        frames.Select(x=>x["picture"]!["id"].S()).SequenceEqual(new[]{rigRed,rigBlue,rigBlue,rigRed}),
                        "Native SamplePose and picture track disagree with confirmed editor frames");
                    That(samples.Length==4&&samples.All(x=>x["duration"].D()==2.5)&&samples.Select(x=>x["time"].D()).SequenceEqual(new[]{.75,2,2.25,0})&&
                         JsonNode.DeepEquals(samples[0]["joints"],middle)&&JsonNode.DeepEquals(samples[1]["joints"],finalJoints)&&
                         JsonNode.DeepEquals(samples[2]["joints"],finalJoints),"Approved runtime did not reproduce playback end and confirmed poses");
                    await p.Click(rigState+".reset");await p.Wait(length+".value==='2.5'");
                    await p.Click(RigControl("rig-undo"));await p.Wait(rigState+".dirty&&"+length+".value==='2'");
                    That((await p.Eval(rigState+".input.value")).S()==originalRig&&Frames(pair.Store).Count==2,"Undo changed previous bytes or committed early");
                    await p.Wait(RigControl("rig-joint-name")+".value==='boom'");
                    await SaveMotion(p,originalRig,3);
                    await Sample(p,"rig",rig,"Open",2,true,rigRed,"255,0,0,255");
                    Console.WriteLine("Restart and approved Run r2: .75, 2, 2.25, 0 native samples and red/blue/blue/red frame links match; 3.5 s draft excluded, r3 restores exact original Rig.");
                    // Edit one existing joint at an actual picture boundary. Keep the full
                    // picture track and every other local transform intact across Save/Undo.
                    await p.Fill(RigControl("rig-joint"),"boom");
                    await Sample(p,"rig",rig,"Open",2,false,rigBlue,"0,0,255,255");
                    string z=RigControl("track-local-translation-2");
                    await p.Wait(z+"&&!"+z+".disabled&&"+rv+".value.keyPose==='ClosedAgain'");
                    await p.Fill(z,"4.125");
                    var changed=Parse(originalRig);
                    changed["actions"]![1]!["keyPoses"]![2]!["transforms"]!["boom"]!["translation"]![2]=4.125;
                    string changedText=(await p.Eval(rigState+".input.value")).S();
                    That(JsonNode.DeepEquals(changed,Parse(changedText))&&Frames(pair.Store).Count==3,"Joint edit escaped the selected picture key");
                    await Sample(p,"rig",rig,"Open",2,false,rigBlue,"0,0,255,255");
                    That(JsonNode.DeepEquals(finalJoints,await p.Eval(rv+".value.pose.joints")),"Private joint leaked into confirmed picture pose");
                    await SaveMotion(p,changedText,4);
                    await Sample(p,"rig",rig,"Open",2,false,rigBlue,"0,0,255,255");
                    await p.Wait(rv+".value.picture.frame==="+J(lastFrame)+"&&"+rv+".value.pose.joints.find(j=>j.id==='boom').local.translation[2]===4.125");
                    var actual=(await p.Eval(rv+".value.pose.joints"))!.AsArray();
                    foreach(var j in finalJoints!.AsArray()){
                        var local=j!["local"]!.DeepClone();
                        if(j["id"].S()=="boom")local["translation"]![2]=4.125;
                        That(JsonNode.DeepEquals(local,actual.Single(x=>x!["id"].S()==j["id"].S())!["local"]),"Other joint local changed");
                    }
                    await Sample(p,"rig",rig,"Open",.75,false,rigRed,"255,0,0,255");
                    That(JsonNode.DeepEquals(middle,await p.Eval(rv+".value.pose.joints")),"Earlier curve changed");
                    await p.Click(RigControl("rig-undo"));await p.Wait(rigState+".dirty");
                    await SaveMotion(p,originalRig,5);
                    Console.WriteLine("PICTURE_PROOF Open/ClosedAgain/boom r4 blue key ID, red .75s and other locals preserved, r5 exact Undo.");
                }
                await p.Click("document.querySelector('#home-button')");await p.Wait("!document.querySelector('#catalog').hidden");
            }
        }
        await using(var host=await StartHome(config))
        await using(var page=await Owner(host))
        {
            await Open(page,"rig");await OpenDoc(page,"rig",rig);
            await page.Fill(RigControl("rig-action"),"Open");await page.Wait(length+".value==='2'&&"+rigState+".saved.value==="+J(originalRig));
            await Sample(page,"rig",rig,"Open",2,true,rigRed,"255,0,0,255");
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
        pass("private Concept reference preview and retirement, actual managed PNG picture-only timeline without Rig and exact native KeyPose picture tracks, simultaneous real skeleton/pixels, boundary/loop sampling, local target-only Save, invalid reference/permission/deletion guards, restart, explicit native pack Run, package restore");
    }
}
