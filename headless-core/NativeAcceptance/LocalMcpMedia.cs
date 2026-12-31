using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task LocalMcpMedia()
    {
        const string projectId="screens",model="editors.get('screens')",ns="Sample.Screens::";
        string source=Path.Combine(tools.Root,"managed media 공방"),store=source+"-store",config=source+".json",instances=source+"-instances";
        string sample=CopyWidgetProject(source),detached=source+"-detached";
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        string Hash(byte[] data)=>Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        File.WriteAllText(config,J(new{mcpInstances=instances,projects=new[]{new{id=projectId,label="Widget",root=source,store,
            projectFile=Path.Combine(source,"project.cproj"),approval,frameRuntime=true,collaborationOwnerHash=Hash(Encoding.ASCII.GetBytes(secret))}}}));
        string adapter=Path.Combine(tools.Repo,"targets/mcp-host/bin/Release/net10.0/Confectory.Mcp.dll");
        var env=McpEnvironment();
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string In(string js)=>Q("iframe[data-project=screens]")+".contentWindow.eval("+J(js)+")";
        async Task<Page> Owner(HomeHost host){
            await host.ParticipantReply("owner screens "+secret,true);
            var p=await browser.NewPage(host.Url);
            await p.Fill(Q("#home-token"),host.Token);await p.Click(Q("#home-connect"));await p.Wait("!"+Q("#catalog")+".hidden");
            await p.Click(Q("#project-list [data-open-project=screens]"));await p.Wait(model+"?.ready===true");
            await p.Fill(Q("#run-target"),OperatingSystem.IsLinux()?"linux":"windows");
            return p;
        }
        async Task Pair(NativeMcpClient c){
            await c.Initialize();
            string instanceId=(await c.Tool("confectory_instances",new{}))["instances"]![0]!["instanceId"].S();
            await c.Tool("confectory_connect",new{instanceId});
        }
        NativeMcpClient Client()=>new(tools.Start(tools.Dotnet,[adapter,"--instances",instances],useTemp:true,interactive:true,environment:env));
        byte[] red=PicturePng(255,0,0),blue=PicturePng(0,0,255),wave=File.ReadAllBytes(Path.Combine(sample,"sounds","knock.wav"));
        string image="",audio="";
        await using(var host=await StartHome(config,environment:env))
        await using(var c=Client())
        await using(var peer=Client())
        await using(var p=await Owner(host)){
            await Pair(c);await Pair(peer);
            await p.Click(Q("#resource-toggle"));await p.Wait(model+".resources?.revision===0");
            async Task<string> Import(string folder,string file,byte[] bytes,int revision){
                string path=Path.Combine(source+"-"+folder,file);Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                HostTools.WriteFixture(path,bytes);await p.ChooseFile("#resource-file",path);await p.Wait(model+".resourceDraft!=null");
                string id=(await p.Eval(model+".resourceDraft.id")).S();
                await p.Click(Q("#resource-import"));await p.Wait(model+".resources.revision==="+revision+"&&!"+model+".resourceSending");
                return id;
            }
            var other=await Import("other","same.png",blue,1);
            image=await Import("red","same.png",red,2);
            audio=await Import("audio","input.wav",wave,3);
            await p.Click(Q("#resource-toggle"));
            await p.Click(Q("#mcp-toggle"));await p.Wait(model+".mcpState!=null");
            await p.Click(Q("#mcp-grant"));await p.Wait(model+".mcpState.active");
            string scopeId=(await c.Tool("confectory_status",new{}))["scope"]!["id"].S();
            await c.Tool("workspace_list",new{scopeId,projectId,media=true},error:true);
            await p.Click(Q("#mcp-revoke"));await p.Wait("!"+model+".mcpState.active");
            await p.Click(Q("#mcp-readonly"));await p.Click(Q("#mcp-grant"));await p.Wait(model+".mcpState.active&&!"+model+".mcpState.readOnly");
            scopeId=(await c.Tool("confectory_status",new{}))["scope"]!["id"].S();
            await peer.Tool("confectory_status",new{});
            That((await c.Names()).Contains("workspace_stage_media"),"Media tool absent");
            var query=new{scopeId,projectId,media=true};
            await c.Tool("workspace_list",new{scopeId,projectId="other",media=true},error:true);
            await c.Tool("workspace_stage",new{scopeId,projectId,changes=new[]{new{id=ns+"Start",field="Image",version=0,value=J(new{id=image,hash=Hash(red)})}}},error:true);
            var blank=await c.Tool("workspace_list",query);
            That(blank["links"]!.AsArray().Count==0,"Unapproved catalog");
            Console.WriteLine("MEDIA read only / wrong project / raw existing scalar bypass refused PASS");
            async Task Grant(string code,string file,string id){
                if(!(await p.Eval(Q("#media-panel")+".open"))!.GetValue<bool>())await p.Click(Q("#media-panel summary"));
                await p.Fill(Q("#media-code"),code);await p.Click(Q("#media-load"));await p.Wait("!"+model+".mediaBusy");
                var note=await p.Eval(Q("#media-status")+".textContent");
                That((await p.Eval(Q("#media-source")+".options.length"))!.I()>=3,"Missing media choices "+note);
                await p.Fill(Q("#media-source"),file);
                string key=(await p.Eval("[..."+Q("#media-slot")+".options].find(x=>x.text.startsWith("+J(ns+id+" / ")+"))?.value??'missing'")).S();
                That(key!="missing","Missing slot "+id+" "+note);
                await p.Fill(Q("#media-slot"),key);await p.Click(Q("#media-allow"));await p.Wait("!"+model+".mediaBusy");
                That((await p.Eval(Q("#media-status")+".textContent")).S().Contains("제안 허용"),"Grant failed");
            }
            async Task InspectProperty(NativeMcpClient reader,string item,string expected,string format){
                var properties=(await reader.Tool("workspace_inspect",new{scopeId,projectId,id=ns+item}))["mediaProperties"]!;
                var row=properties.AsArray().Single()!;
                That(row["format"].S()==format&&row["permission"].S()==expected&&
                    (row["links"]!.AsArray().Count>0)==(expected=="review_required")&&
                    !new[]{audio,image,other,Hash(wave),Hash(red),"same.png","input.wav"}.Any(properties.ToJsonString().Contains),"Unscoped media metadata");
                if(item=="Primary")That(row["button"].S()==ns+"Start","Sound usage not resolved");
            }
            await InspectProperty(c,"Start","owner_source_selection","png");
            await Grant(blank["code"].S(),image,"Start");
            await InspectProperty(c,"Start","review_required","png");
            await InspectProperty(peer,"Start","owner_source_selection","png");
            var single=await c.Tool("workspace_list",query);
            string key=single["links"]![0]!["link"].S();
            var pending=await c.Tool("workspace_stage_media",new{scopeId,projectId,links=new[]{key}});
            string pendingId=pending["task"].S();
            That((await p.Eval("request('/home/mcp/media',"+J(new{id=projectId,operation="allow",code=blank["code"].S(),revision=0,resourceRevision=3,
                source=audio,hash=Hash(wave),objectId=ns+"Back",field="Image",version=0})+").then(()=>200,e=>e.status)")).I()==409,"Sound accepted on Image");
            await p.Click(Q("#resource-toggle"));await p.Wait(model+".resourceOpen");
            await Import("new","other.png",PicturePng(0,255,0),4);
            await p.Click(Q("#resource-close"));await p.Click(Q("#mcp-toggle"));await p.Wait(model+".mcpState?.active");
            That((await c.Tool("workspace_list",query))["links"]!.AsArray().Count==0&&
                !(await c.Tool("workspace_changes",new{scopeId,projectId,task=pendingId}))[0]!["review"]!["current"]!.GetValue<bool>(),"Stale resource grant active");
            That((await p.Eval("request('/home/mcp/review',"+J(new{id=projectId,task=pendingId,approve=true})+").then(()=>200,e=>e.status)")).I()==409,"Stale approval");
            if(!(await p.Eval(Q("#media-panel")+".open"))!.GetValue<bool>())await p.Click(Q("#media-panel summary"));
            Console.WriteLine("MEDIA invalid type refused / resource revision invalidated pending approval PASS");
            await p.Click(Q("#media-clear"));await p.Wait("!"+model+".mediaBusy");
            await c.Tool("workspace_stage_media",new{scopeId,projectId,links=new[]{key}},error:true);
            string code=(await c.Tool("workspace_list",query))["code"].S();
            await Grant(code,image,"Start");await Grant(code,audio,"Primary");
            var catalog=await c.Tool("workspace_list",query);string text=catalog.ToJsonString();
            var links=catalog["links"]!.AsArray().Select(l=>l!["link"].S()).ToArray();
            That(links.Length==2&&text.Contains(Hash(red))&&text.Contains(Hash(wave))&&!text.Contains(other)&&
                !text.Contains(Hash(blue))&&!text.Contains("base64")&&!text.Contains(source),"Unapproved metadata");
            That((await c.Tool("workspace_list",new{scopeId,projectId,media=true,query=image}))["links"]!.AsArray().Count==1,"Wrong ID filter");
            That((await peer.Tool("workspace_list",query))["links"]!.AsArray().Count==0,"Other client disclosure");
            That(catalog["links"]!.AsArray().All(link=>link!["slot"]!["button"].S()==ns+"Start"&&link["slot"]!["panel"].S()==ns+"Left"&&
                link["slot"]!["action"].S()==ns+"ActivateBody"),"Public button relationship mismatch "+text);
            var plan=new{scopeId,projectId,links};
            await peer.Tool("workspace_stage_media",plan,error:true);
            await c.Tool("workspace_stage_media",new{scopeId,projectId,links=new[]{links[0],links[0]}},error:true);
            await c.Tool("workspace_stage_media",new{scopeId,projectId,links,path="/invalid"},error:true);
            async Task Review(string id){
                await p.Wait("!"+model+".mcpSending");await p.Click(Q("#mcp-refresh"));
                await p.Wait("!"+model+".mcpSending&&"+model+".mcpState.proposals.some(x=>x.task==="+J(id)+")");
                await p.Fill(Q("#mcp-proposals"),id);await p.Wait("!"+Q("#mcp-review-open")+".disabled");
                await p.Click(Q("#mcp-review-open"));
                await p.Wait(model+".workerReview?.task==="+J(id)+"&&"+model+".workerReview.mcp&&!"+Q("#worker-review")+".hidden");
            }
            var staged=(await c.Tool("workspace_stage_media",plan))["task"].S();
            That((await peer.Tool("workspace_changes",new{scopeId,projectId,task=staged})).AsArray().Count==0,"Other client review");
            string draft=Page.State(ns+"Back","Name");
            await p.Eval(In(Page.OpenAction(ns+"Back")));await p.Wait(In("windows.has("+J(ns+"Back")+")"));
            await p.Fill(In(draft+".input"),"Private draft");
            await Review(staged);
            That((await p.Eval(Q("#worker-group-review")+".textContent.includes('ActivateBody')"))!.GetValue<bool>(),"Missing human context");
            That(Frames(store).Count==0&&(await p.Eval(model+".workerReview.atomic"))!.GetValue<bool>(),"Preapproval write");
            await p.Click(Q("#worker-approve"));
            try{await p.Wait(model+".info.revision===1");}
            catch{Console.WriteLine("Review: "+await p.Eval(Q("#worker-review-status")+".textContent"));throw;}
            That(Frames(store).Single().Commit["Changes"]!.AsArray().Count==2,"Partial grant");
            Console.WriteLine("MEDIA two clients / duplicate / path / revoke / exact same-name PNG + WAV atomic Home review r1 PASS");
            await InspectProperty(c,"Start","owner_edit_only","png");
            await InspectProperty(c,"Primary","owner_edit_only","wav");
            Console.WriteLine("PROPERTY exact object use, client grant isolation, committed PNG and WAV references redacted");
            await c.Tool("workspace_stage_media",plan,error:true);
            await c.Tool("workspace_read",new{scopeId,projectId,id=ns+"Start",field="Image"},error:true);
            await p.Click(In(Q("#history-toggle")));await p.Wait(In(Q("[data-media-undo='1']")));await p.Click(In(Q("[data-media-undo='1']")));
            try{await p.Wait(model+".info.revision===2");}
            catch{Console.WriteLine("Undo: "+await p.Eval(In(Q("#history-status")+".textContent")));throw;}
            That(Frames(store).Last().Commit["Changes"]!.AsArray().All(x=>x!["Value"].S()==""),"Media Undo did not restore both");
            await p.Click(In(Q("#history-toggle")));
            await Grant(code,image,"Start");await Grant(code,audio,"Primary");
            var next=(await c.Tool("workspace_list",query))["links"]!.AsArray().Select(l=>l!["link"].S()).ToArray();
            await Review((await c.Tool("workspace_stage_media",new{scopeId,projectId,links=next}))["task"].S());
            await p.Click(Q("#worker-approve"));await p.Wait(model+".info.revision===3");
            That((await p.Eval(In(draft+".dirty&&"+draft+".input.value==='Private draft'")))!.GetValue<bool>(),"Lost unrelated draft");
            Console.WriteLine("MEDIA unrelated draft intact / Start→Left→ActivateBody preserved PASS");
            Console.WriteLine("MEDIA stale refused / atomic history Undo r2 / fresh consent r3 PASS");
        }
        await using(var host=await StartHome(config,environment:env))
        await using(var c=Client())
        await using(var p=await Owner(host)){
            await Pair(c);
            That((await c.Tool("confectory_status",new{}))["scope"]==null,"Restored grant after restart");
            await CheckTextPlay(p,host,3,ns+"Start",entry=>{
                That(entry["typedData"]!["Image"]!["scalar"].S()==J(new{id=image,hash=Hash(red)}),"Wrong PNG");
            },async game=>{
                await game.Wait("!window.opener&&runOutput?.surfaceCursor&&job.frame.inputEnabled&&!listen.disabled");
                await game.Wait("canvas.getContext('2d').getImageData(0,0,canvas.width,canvas.height).data.some((x,i,p)=>i%4===0&&x===255&&p[i+1]===0&&p[i+2]===0)");
                await game.PointerClick(Q("#listen"));await game.Wait("!!runOutput.audioCursor&&document.activeElement===canvas");
                await game.KeyPress("Enter","Enter",13);await game.Wait("job.frame.inputAck>=1&&runOutput.samplesScheduled>0");
            });
            string build=(await p.Eval(model+".jobs.find(j=>!j.playerWindow&&j.state==='completed'&&j.kind!=='run')?.id??"+model+".jobs.at(-1).id")).S();
            var receipt=Parse(File.ReadAllText(Path.Combine(await host.Artifact(build),"reconstruction-receipt.json")));
            string output=receipt["report"]!["output"].S();
            foreach(var (id,bytes) in new[]{(image,red),(audio,wave)})
                That(File.ReadAllBytes(Path.Combine(output,"assets",id)).SequenceEqual(bytes),"Packaged bytes");
            foreach(string file in Directory.GetFiles(output,"*",SearchOption.AllDirectories)){
                string copy=Path.Combine(detached,Path.GetRelativePath(output,file));
                Directory.CreateDirectory(Path.GetDirectoryName(copy)!);HostTools.WriteFixture(copy,File.ReadAllBytes(file));
            }
        }
        var result=await tools.Command(tools.Dotnet,[Path.Combine(detached,"Confectory.App.dll"),"--check-input","Enter"],30,useTemp:true);
        That(result.Code==0&&result.Out.Contains("value=1 pcm="+Hash(wave[44..])),"Detached PCM "+result.Err+result.Out);
        Same(source,original);
        Console.WriteLine("MEDIA r3 restart no grants / exact PNG pixels + WAV scheduler / detached Enter PCM "+Hash(wave[44..])+" PASS");
        pass("Home MCP explicit project media grants, exact linked bytes, independent Play and detached PCM after shutdown");
    }
}
