using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public Task LocalMcpResourceCall()=>ResourceCall(false);
    public Task LocalMcpMixedCall()=>ResourceCall(true);
    public Task LocalMcpPinEdit()=>ResourceCall(true,true);
    public Task LocalMcpPackUse()=>ResourceCall(false,optional:true);
    public Task LocalMcpPackSet()=>ResourceCall(false,optional:true,group:true);
    public Task LocalMcpPackImpact()=>ResourceCall(false,optional:true,group:true,impact:true);
    public Task LocalMcpPackSwap()=>ResourceCall(false,optional:true,group:true,impact:true,swap:true);
    public Task LocalMcpPackSplit()=>ResourceCall(false,optional:true,group:true,impact:true,swap:true,split:true);
    public Task LocalMcpMediaSplit()=>ResourceCall(true,transfer:true);
    public Task LocalMcpMediaInitial()=>ResourceCall(true,initialGroup:true);
    public Task LocalMcpMediaJoint()=>ResourceCall(true,initialGroup:true,jointMedia:true);
    public Task LocalMcpMediaRebind()=>ResourceCall(true,transfer:true,rebind:true);
    async Task ResourceCall(bool mixed,bool pinEdit=false,bool optional=false,bool group=false,bool impact=false,bool swap=false,bool split=false,bool transfer=false,bool initialGroup=false,bool jointMedia=false,bool rebind=false)
    {
        const string projectId="screens",model="editors.get('screens')",ns="Blank.Panel::";
        string source=Path.Combine(tools.Root,"typed resource 공방"),store=source+"-store",config=source+".json",instances=source+"-instances";
        var blank=Path.Combine(tools.Repo,"examples","blank-panel");
        void Copy(string from,string dest)
        {
            Directory.CreateDirectory(dest);
            foreach(var path in Directory.GetFiles(from).Where(path=>Path.GetExtension(path) is ".celem" or ".csbody"||Path.GetFileName(path)=="pack.cpack"))
                HostTools.WriteFixture(Path.Combine(dest,Path.GetFileName(path)),File.ReadAllBytes(path));
        }
        Copy(blank,source);
        foreach(var corePack in new[]{"ui-order","window-placement","base-ui","runtime-base","run-surface","frame-control"})
            Copy(Path.Combine(tools.Repo,"packs",corePack),Path.Combine(source,"packs",corePack));
        Copy(Path.Combine(tools.Repo,"targets","dotnet"),Path.Combine(source,"dotnet"));
        string manifest=File.ReadAllText(Path.Combine(blank,"project.cpack")).Replace("../../packs/","packs/").Replace("../../targets/dotnet/","dotnet/");

        const string fn="Confectory.ResourceInspection::Width",button=ns+"Widget__Board__Left";
        string detached=source+"-detached";
        foreach(var (name,dir,v) in new[]{("FileStream","file-stream","0.1.0"),("ProjectResources","project-resources","0.1.0"),
            ("ResourceTypes","resource-types","1"),("ResourceInspection","resource-inspection","1")}){
            Copy(Path.Combine(tools.Repo,"packs",dir),Path.Combine(source,"packs",dir));
            var direct=optional&&name!="ResourceTypes"?"":$" dependency Confectory.{name} version \"{v}\";";
            manifest=manifest.Replace("element Start",$"registry Confectory.{name} \"packs/{dir}/pack.cpack\";{direct}\nelement Start");
        }
        // The approved pack also declares two ineligible functions. Neither
        // may become selectable even though the execution target is Linux.
        var packRoot=Path.Combine(source,"packs","resource-inspection");
        foreach(var name in new[]{"LinuxOnly","WrongInput"}){
            var path=Path.Combine(packRoot,"pack.cpack");
            Write(packRoot,"pack.cpack",File.ReadAllText(path).Replace("}",$"element {name} function \"{name}.celem\";\nelement {name}Body implementation \"{name}Body.celem\";\n}}"));
            string declaration=File.ReadAllText(Path.Combine(packRoot,"Width.celem")).Replace("::Width","::"+name);
            var signature=declaration.Split('(')[1].Split(' ')[0];
            if(name=="WrongInput")declaration=declaration.Replace(signature,"long");
            Write(packRoot,name+".celem",declaration);
            Write(packRoot,name+"Body.celem",$"implementation Confectory.ResourceInspection::{name}Body for Confectory.ResourceInspection::{name} ({(name=="WrongInput"?"long":signature)} asset) -> int {{ body {(name=="LinuxOnly"?"linux":"common")} \"{name}.csbody\"; }}");
            Write(packRoot,name+".csbody","return -1;");
        }
        const string pack="Confectory.ResourceInspection";
        if(transfer){
            // Two compatible public functions with different pin names. An identical
            // CLR signature with reversed media kinds must never appear as a swap.
            foreach(var (prior,to) in new[]{("Advance","AdvanceMore"),("MediaInfo","MediaPlus"),("MediaInfo","WrongOrder")}){
                string file=Path.Combine(packRoot,"pack.cpack");
                Write(packRoot,"pack.cpack",File.ReadAllText(file).Replace("}",$"element {to} function \"{to}.celem\";\nelement {to}Body implementation \"{to}Body.celem\";\n}}"));
                foreach(string suffix in new[]{".celem","Body.celem",".csbody"}){
                    string text=File.ReadAllText(Path.Combine(packRoot,prior+suffix)).Replace(prior,to).Replace("clip","sample")
                        .Replace("remaining","leftover").Replace("width","pixels").Replace("picture","icon")
                        .Replace("position+step","position+step+1").Replace("return frames;","return frames+1;");
                    if(to=="WrongOrder"&&suffix==".celem")text=text.Replace("_icon ","_temp ").Replace("_sample ","_icon ").Replace("_temp ","_sample ");
                    Write(packRoot,to+suffix,text);
                }
            }
        }

        const string offset="Confectory.IntegerOffset",scale="Confectory.IntegerScale";
        if(group)foreach(var name in new[]{"Offset","Scale","Range"}){
            var dir="integer-"+name.ToLowerInvariant();
            Copy(Path.Combine(tools.Repo,"packs",dir),Path.Combine(source,"packs",dir));
            manifest=manifest.Replace("element Start",$"registry Confectory.Integer{name} \"packs/{dir}/pack.cpack\";\nelement Start");
        }
        Write(source,"project.cproj",manifest);
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        string Hash(byte[] data)=>Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        File.WriteAllText(config,J(new{mcpInstances=instances,projects=new[]{new{id=projectId,label="Widget",root=source,store,
            projectFile=Path.Combine(source,"project.cproj"),approval,frameRuntime=true,configurationPack=optional&&!group?pack:null,widgetPackCandidates=group?new[]{pack,offset,scale}:null,allowWidgetPackApproval=optional,collaborationOwnerHash=Hash(Encoding.ASCII.GetBytes(secret))}}}));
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

        byte[] red=PicturePng(255,0,0),blue=PicturePng(0,0,255);
        static byte[] Wave(int count){
            using var file=new MemoryStream();
            using var w=new BinaryWriter(file);
            w.Write("RIFF"u8);w.Write(36+2*count);w.Write("WAVEfmt "u8);w.Write(16);w.Write(65537);
            w.Write(16000);w.Write(32000);w.Write(0x00100002);w.Write("data"u8);w.Write(count*2);
            for(int i=0;i<count;i++)w.Write((short)i);
            return file.ToArray();
        }
        var longClip=Wave(11);string image="",clip="",other="";
        async Task OpenLayout(Page p,string selected=button){
            const string root=ns+"Widget__Board";
            await p.Wait(In("catalogEntries.has("+J(selected)+")"));
            await p.Eval(In("finderSelection.clear();finderSelection.add("+J(root)+");renderSelection()"));
            await p.Click(In(Q("#layout-open")));
            // Ignore transient rows from the previous render. Read and click
            // the live checkbox together, after this document has opened.
            var select=Q("[data-layout-select='"+selected+"']");
            await p.Wait(In("uiCatalog.root==="+J(root)+"&&layoutState.ids.has("+J(selected)+")&&"+select+"!=null"));
            await p.Eval(In("(()=>{const row="+select+";if(!row.checked)row.click();return row.checked})()"));
        }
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
            other=await Import("other","same.png",blue,1);
            image=await Import("red","same.png",red,2);
            await p.Click(Q("#resource-toggle"));
            await p.Click(Q("#mcp-toggle"));await p.Wait(model+".mcpState!=null");
            await p.Click(Q("#mcp-grant"));await p.Wait(model+".mcpState.active");
            string scopeId=(await c.Tool("confectory_status",new{}))["scope"]!["id"].S();
            await c.Tool("workspace_list",new{scopeId,projectId,media=true},error:true);
            if(optional){
                var list=await c.Tool("workspace_list",new{scopeId,projectId,packs=true,query="png"});
                var leaf=await c.Tool("workspace_list",new{scopeId,projectId,packs=true,query="FileStream"});
                That(leaf["packs"]!.AsArray().Single()!["status"].S()=="registered","Unexpected dependency before approval");
                Console.WriteLine("PACK only registered at r0, PNG query returns "+list["packs"]![0]!["namespace"].S());
                That(list["packs"]!.AsArray().Single()!["status"].S()=="requestable"&&!list.ToJsonString().Contains(".csbody"),"Wrong registry status");
                That(!(await c.Names()).Contains("workspace_request_pack"),"read offered use");
                await c.Tool("workspace_request_pack",new{scopeId,projectId,pack},true);
            }
            await p.Click(Q("#mcp-revoke"));await p.Wait("!"+model+".mcpState.active");
            await p.Click(Q("#mcp-readonly"));await p.Click(Q("#mcp-grant"));await p.Wait(model+".mcpState.active&&!"+model+".mcpState.readOnly");
            scopeId=(await c.Tool("confectory_status",new{}))["scope"]!["id"].S();
            await peer.Tool("confectory_status",new{});
            That((await c.Names()).Contains("workspace_stage_media"),"Media tool absent");
            var query=new{scopeId,projectId,media=true};
            await c.Tool("workspace_list",new{scopeId,projectId="other",media=true},error:true);

            async Task<JsonNode> Details()=> (await c.Tool("workspace_list",new{scopeId,projectId,packs=true,pack,target="linux"}))!;
            async Task<JsonNode> Ask(long revision){
                var d=await Details();
                var calls=d["functions"]!.AsArray();
                That(d["revision"].I()==revision&&d["version"].S()=="1"&&d["dependencies"]!.AsArray().Count==3&&
                    calls.Single(row=>row!["id"].S()==fn)!["targets"]!["linux"].S()=="linux"&&
                    !d.ToJsonString().Contains("LinuxOnly")&&!d.ToJsonString().Contains("WrongInput"),"Incorrect dependency/contract");
                var proof=d["proof"].S();
                object Args(string version="1",string target="linux",string function=fn)=>new{scopeId,projectId,pack,version,target,function,proof,revision};
                await c.Tool("workspace_request_pack",Args(version:"2"),true);
                await c.Tool("workspace_request_pack",Args(target:"android"),true);
                await c.Tool("workspace_request_pack",Args(function:pack+"::LinuxOnly"),true);
                var ticket=(await c.Tool("workspace_request_pack",Args()))["ticket"].S();
                That((await c.Tool("workspace_request_pack",Args()))["ticket"].S()==ticket,"Request duplicated");
                That(!(await peer.Tool("workspace_list",new{scopeId,projectId,packs=true,pack})).ToJsonString().Contains(ticket),"Peer read ticket");
                return Parse(J(new{id=projectId,operation="approve",proof,ticket}))!;
            }
            async Task Decide(string op,int expect){
                await p.Wait("!"+model+".mcpSending");await p.Click(Q("#mcp-refresh"));
                string el=Q("[data-pack-decision="+op+"]");
                await p.Wait("!"+model+".mcpSending&&"+el+"&&!"+el+".disabled");
                await p.PointerClick(el);
                await p.Wait("!"+model+".mcpSending&&"+model+".info.revision==="+expect+(group&&op=="withdraw"?"":"&&!"+el));
            }
            var stale=optional?await Ask(0):null;
            var created=await c.Tool("workspace_stage_widget",new{scopeId,projectId,revision=0,entry=ns+"Entry",screen="Board",state="Points",type="int",initial=swap?3:17,
                buttons=new[]{new{id="Left",key="Enter",label=pinEdit||transfer||initialGroup?"앞으로":"A",function="Boost",input="x",expression="x + 1"},
                    new{id="Right",key="Space",label=transfer||initialGroup?"확인":swap?"A":"B",function="Triple",input="x",expression="x - 1"}}});
            await Review(created["task"].S());await p.Click(Q("#worker-approve"));await p.Wait(model+".info.revision===1");
            Console.WriteLine("REFERENCE empty scaffold + approved independent screen r1");
            if(optional){
                async Task Refuse(JsonNode old)=>That((await p.Eval("request('/home/mcp/pack',"+old.ToJsonString()+").then(()=>200,e=>e.status)")).I()==409,"Expired approval");
                await Refuse(stale!);
                var disconnected=await Ask(1);
                await c.Tool("confectory_disconnect",new{});
                await Refuse(disconnected);
                string instanceId=(await c.Tool("confectory_instances",new{}))["instances"]![0]!["instanceId"].S();
                await c.Tool("confectory_connect",new{instanceId});
                That((await c.Tool("confectory_status",new{}))["scope"]!["id"].S()==scopeId,"Scope lost");
                var first=await Ask(1);
                await Decide("reject",1);await Refuse(first);
                if(group){
                    async Task<JsonNode> Find(string id)=>await c.Tool("workspace_list",new{scopeId,projectId,packs=true,pack=id,target="linux"});
                    var a=await Find(offset);var b=await Find(scale);
                    That(a["version"].S()=="1"&&b["version"].S()=="2"&&a["dependencies"]![0]!["namespace"].S()=="Confectory.IntegerRange","Unexpected public contract");
                    object Need(string id,JsonNode info,string? version=null)=>new{pack=id,version=version??info["version"].S(),
                        function=info["functions"]![0]!["id"].S(),proof=info["proof"].S(),target="linux"};
                    var one=Need(offset,a);var two=Need(scale,b);
                    object Both(params object[] needs)=>new{scopeId,projectId,revision=1,needs};
                    const string request="workspace_request_pack";
                    await c.Tool(request,Both(one,Need(scale,b,"1")),true);
                    await c.Tool(request,Both(one,one),true);
                    await c.Tool(request,Both(one,Need("Absent",b)),true);
                    var ticket=(await c.Tool(request,Both(one,two)))["ticket"].S();
                    That((await c.Tool(request,Both(two,one)))["ticket"].S()==ticket,"Reordering duplicated request");
                    await c.Tool(request,Both(one),true);
                    await p.Click(Q("#mcp-refresh"));await p.Wait("!"+model+".mcpSending&&"+model+".mcpState.packUse?.rows.length===1");
                    var deps=await p.Eval(model+".mcpState.packUse.rows[0].dependencies");
                    That(deps!.AsArray().Count==1&&deps[0]!["parents"]!.AsArray().Count==2&&Frames(store).Count==1,"Wrong dependency union or partial commit");
                    await Decide("approve",2);
                    await peer.Tool(request,Both(one,two),true);
                    That((await Find(offset))["direct"]!.GetValue<bool>()&&(await Find(scale))["direct"]!.GetValue<bool>(),"Missing grant");
                    if(impact){
                        const string id=ns+"Widget__Board__Right",root=ns+"Widget__Board";
                        async Task<JsonNode> Usage(string owner)=>await c.Tool("workspace_list",new{scopeId,projectId,packs=true,pack=owner,usage=true});
                        async Task Submit(object args,int next){
                            var result=await c.Tool("workspace_stage",args);
                            await Review(result["task"].S());
                            await p.Click(Q("#worker-approve"));await p.Wait(model+".info.revision==="+next);
                        }
                        That((await Usage("Confectory.IntegerRange"))["parents"]!.AsArray().Count==2,"Missing shared parents");
                        var widget=(await c.Tool("workspace_list",new{scopeId,projectId}))["widget"]!;
                        var initial=widget["controls"]!.AsArray().Single(x=>x!["id"].S()==id)!;
                        var fnId=offset+"::Apply";
                        var sig=widget["functions"]!.AsArray().Single(x=>x!["id"].S()==fnId)!["signature"].S();
                        var change=new Dictionary<string,object>{{"$ref",fnId},{"signature",sig},{"packVersion","1"},
                            {"arguments",new object[]{new{name="amount",source=root},new{name="step",literal=2}}},{"result",root}};
                        var seed=new List<object>{new{id,field="Action",version=initial["version"].I(),value=change}};
                        if(swap){
                            var left=widget["controls"]!.AsArray().Single(x=>x!["id"].S()==button)!;
                            var otherValue=new Dictionary<string,object>(change){["arguments"]=new object[]{new{name="amount",source=root},new{name="step",literal=4}}};
                            if(split){
                                otherValue["$ref"]=scale+"::Apply";otherValue["packVersion"]="2";
                                otherValue["signature"]=widget["functions"]!.AsArray().Single(x=>x!["id"].S()==scale+"::Apply")!["signature"].S();
                                otherValue["arguments"]=new object[]{new{name="amount",source=root},new{name="factor",literal=4}};
                            }
                            seed.Add(new{id=button,field="Action",version=left["version"].I(),value=otherValue});
                        }
                        await Submit(new{scopeId,projectId,revision=2,changes=seed},3);
                        async Task CheckReason(string reason,long at,bool retained){
                            var data=await Usage(offset);
                            That(data["revision"].I()==at&&data["retained"]!.GetValue<bool>()==retained&&
                                data["uses"]!.AsArray().Any(x=>x!["reason"].S()==reason&&x["function"].S()==fnId&&x["id"].S()==id),"Wrong impact "+data);
                        }
                        await CheckReason("current",3,true);
                        var edges=(await Usage(offset))["uses"]![0]!["edges"]!;
                        That(edges["screen"].S()==root&&edges["links"]!.AsArray().Select(x=>x!["kind"].S()).SequenceEqual(["read","write"])&&
                            edges["links"]!.AsArray().All(x=>x!["id"].S()==root),"Missing input/result objects");
                        Console.WriteLine("IMPACT same state read and written, distinct pins at r3");
                        var alt=await c.Tool("workspace_inspect",new{scopeId,projectId,id,bindingRevision=3,alternatives=true});
                        That(alt["alternatives"]!.AsArray().Any(x=>x!["id"].S()==scale+"::Apply"&&x["version"].S()=="2"&&
                            x["targets"]!["linux"].S()=="common"&&x["mapping"]![1]!["to"].S()=="factor"),"Bad alternative "+alt);
                        object Split(int bindingRevision,object[] replacements)=>new{scopeId,projectId,id,bindingRevision,alternatives=true,additionalIds=new[]{button},replacements};
                        object leftChoice=new{id=button,function=fnId},rightChoice=new{id,function=scale+"::Apply"};
                        object Inspect(int bindingRevision,string replacement)=>split?
                            Split(bindingRevision,[leftChoice,new{id,function=replacement}]):swap?
                            new{scopeId,projectId,id,bindingRevision,alternatives=true,replacement,additionalIds=new[]{button}}:
                            new{scopeId,projectId,id,bindingRevision,alternatives=true,replacement};
                        if(swap){
                            var check=await c.Tool("workspace_inspect",new{scopeId,projectId,id,bindingRevision=3,alternatives=true,additionalIds=new[]{button}});
                            if(split){
                                That(check["alternatives"]!.AsArray().Count==0,"No common action expected");
                                var leftOptions=await c.Tool("workspace_inspect",new{scopeId,projectId,id=button,bindingRevision=3,alternatives=true});
                                That(leftOptions["alternatives"]!.AsArray().Any(x=>x!["id"].S()==fnId),"Missing exact left option");
                                foreach(object[] invalid in new object[][]{[leftChoice],[rightChoice,rightChoice],
                                    [rightChoice,new{id=root,function=fnId}],[rightChoice,new{id=button,function=scale+"::Apply"}],
                                    [rightChoice,new{id=button,function="Other::Apply"}],[leftChoice,rightChoice,new{id=root,function=fnId}]})
                                    await c.Tool("workspace_inspect",Split(3,invalid),true);
                                await c.Tool("workspace_inspect",new{scopeId,projectId,id,bindingRevision=3,alternatives=true,additionalIds=new[]{button},replacement=fnId,replacements=new[]{leftChoice,rightChoice}},true);
                                // The local grant publishes confirmed calls to both clients. It must never publish personal drafts or tasks.
                                var publicPreview=await peer.Tool("workspace_inspect",Inspect(3,scale+"::Apply"));
                                That(publicPreview["proposal"]!["changes"]!.AsArray().Count==2&&Frames(store).Count==3,"Preview mutated state");
                                await peer.Tool("workspace_inspect",new{scopeId,projectId="other",id,bindingRevision=3,alternatives=true},true);
                                Console.WriteLine("SPLIT missing, duplicate, outside set, unchanged, unauthorized, ambiguous and cross-project refused");
                            }else That(check["additional"]![0]!["id"].S()==button&&check["additional"]![0]!["label"].S()==check["label"].S()&&
                                check["alternatives"]!.AsArray().Single(x=>x!["id"].S()==scale+"::Apply")!["additionalMappings"]![0]!["mapping"]![1]!["from"].S()=="step","Wrong sibling mapping");
                            foreach(var additionalIds in new[]{new[]{id},new[]{button,button},new[]{root},new[]{button,"Missing"},Array.Empty<string>(),new[]{"1","2","3","4"}})
                                await c.Tool("workspace_inspect",new{scopeId,projectId,id,bindingRevision=3,alternatives=true,additionalIds,replacement=scale+"::Apply"},true);
                            Console.WriteLine("SWAP same caption A, duplicate, empty, oversized, missing and non-button batches refused");
                        }
                        foreach(string wrong in new[]{fnId,"Apply","Other::Apply",fn,"Confectory.BaseUI::CreateText"})
                            await c.Tool("workspace_inspect",Inspect(3,wrong),true);
                        async Task Replace(int revision){
                            var d=await c.Tool("workspace_inspect",Inspect(revision,scale+"::Apply"));
                            var proposal=d["proposal"]!;
                            var rows=proposal["changes"]!;
                            var args=new{scopeId,projectId,revision,changes=rows};
                            That(Frames(store).Count==revision&&rows[0]!["value"]!["arguments"]![1]!["literal"].I()==2,"Changed preview or input");
                            if(swap){
                                That(rows.AsArray().Count==2&&rows[1]!["id"].S()==button&&rows[1]!["value"]!["arguments"]![1]!["literal"].I()==4,"Wrong sibling");
                                var bad=rows.DeepClone();
                                bad[1]!["version"]=99;
                                await c.Tool("workspace_stage",new{scopeId,projectId,revision,changes=bad},true);
                                bad=rows.DeepClone();bad[1]!["value"]!["arguments"]![1]!["literal"]=false;
                                await c.Tool("workspace_stage",new{scopeId,projectId,revision,changes=bad},true);
                                That(Frames(store).Count==revision,"Partial update");
                            }
                            if(split){
                                That(rows[0]!["id"].S()==id&&rows[0]!["value"]!["$ref"].S()==scale+"::Apply"&&
                                    rows[1]!["value"]!["$ref"].S()==fnId&&rows[1]!["value"]!["arguments"]![1]!["name"].S()=="step"&&
                                    d["replacements"]![1]!["version"].S()=="1"&&d["replacements"]![1]!["mapping"]![1]!["from"].S()=="factor","Wrong caller or ABI");
                                var reordered=await c.Tool("workspace_inspect",Split(revision,[rightChoice,leftChoice]));
                                That(JsonNode.DeepEquals(proposal,reordered["proposal"]),"Inferred by array order");
                            }
                            if(swap&&revision==3){
                                await p.Click(Q("#mcp-panel-close"));await OpenLayout(p,button);
                                async Task Draft(string before,string after,bool dirty){
                                    await p.Click(In(Q("[data-call-edit='"+button+"']")));
                                    var literal=In(Q(split?"[data-call-literal=factor]":"[data-call-literal=step]"));
                                    await p.Wait(literal+"?.value==="+J(before));
                                    await p.Fill(literal,after);await p.Click(In(Q("#widget-call-apply")));
                                    await p.Wait(In("!$('widget-call-editor')&&layoutDirty().length==="+(dirty?1:0)));
                                }
                                await Draft("4","24681357",true);
                                var snapshot=await c.Tool("workspace_inspect",Inspect(revision,scale+"::Apply"));
                                That(!snapshot.ToJsonString().Contains("24681357")&&
                                    snapshot["proposal"]!["changes"]![1]!["value"]!["arguments"]![1]!["literal"].I()==4,"Local draft published");
                                await p.Click(In(Q("#layout-close")));await p.Click(Q("#mcp-toggle"));
                                var blocked=(await c.Tool("workspace_stage",args))["task"].S();
                                if(split)That((await peer.Tool("workspace_changes",new{scopeId,projectId,task=blocked})).AsArray().Count==0,"Peer saw submitted task");
                                await Review(blocked);
                                That((await p.Eval(model+".workerReview.native&&"+model+".workerReview.targets.length===2"))!.GetValue<bool>(),"Selectable partial approval");
                                await p.Click(Q("#worker-approve"));
                                await p.Wait(Q("#worker-review-status")+".textContent.includes('미저장 초안 보존')");
                                That(Frames(store).Count==3,"Dirty sibling partially approved");
                                await p.Click(Q("#mcp-panel-close"));await OpenLayout(p,button);
                                await Draft("24681357","4",false);
                                await p.Click(In(Q("#layout-close")));await p.Click(Q("#mcp-toggle"));
                                Console.WriteLine("SWAP local sibling draft blocked whole approval, not sent, recovered and reverted in Home");
                            }
                            await Submit(args,revision+1);
                            if(swap)That(Frames(store).Last().Commit["Changes"]!.AsArray().Count==2,"Not grouped");
                            await c.Tool("workspace_stage",args,true);
                        }
                        await Replace(3);await CheckReason("undo",4,true);
                        await c.Tool("workspace_inspect",Inspect(3,scale+"::Apply"),true);
                        await p.Click(Q("#mcp-refresh"));
                        await p.Wait("!"+model+".mcpSending&&"+Q("#pack-use")+".textContent.includes('교체 r4')");
                        That((await p.Eval("request('/home/mcp/pack',{id:'screens',operation:'withdraw',proof:"+model+
                            ".mcpState.packUse.packs.find(x=>x.pack==='"+offset+"').proof}).then(()=>200,e=>e.status)")).I()==409,"Removed restorable caller");
                        Console.WriteLine("IMPACT current r3 → Undo r4, exact ID + target, wrong function and stale rejected");
                        await p.Click(In(Q("#history-toggle")));var back=In(Q("[data-call-undo='4']"));
                        await p.Wait(back);await p.Click(back);await p.Wait(model+".info.revision===5");
                        await p.Click(In(Q("#history-toggle")));await CheckReason("current",5,true);
                        if(swap)That(Frames(store).Last().Commit["Changes"]!.AsArray().Count==2&&
                            (await Usage(offset))["uses"]!.AsArray().Count(x=>x!["reason"].S()=="current")==(split?1:2),"Partial Undo");
                        await Replace(5);await CheckReason("undo",6,true);
                        await p.Click(Q("#mcp-panel-close"));
                        await OpenLayout(p,id);
                        await p.Click(In(Q("[data-call-edit='"+id+"']")));
                        var input=In(Q("[data-call-literal=factor]"));
                        await p.Wait(input+"?.value==='2'");await p.Fill(input,"3");await p.Click(In(Q("#widget-call-apply")));
                        await p.Wait(In("layoutDirty().length===1&&!$('layout-save').disabled"));await p.Click(In(Q("#layout-save")));
                        await p.Wait(model+".info.revision===7&&"+In("!layoutDirty().length"));
                        await p.Click(In(Q("#layout-close")));await p.Click(Q("#mcp-toggle"));
                        That(Frames(store).Last().Commit["WorkerOrigin"]==null,"Owner Save routed to Worker");
                        await CheckReason("superseded",7,swap);
                        if(split){
                            That((await Usage(offset))["uses"]!.AsArray().Any(x=>x!["id"].S()==button&&x["reason"].S()=="current"),"Lost left caller");
                            That((await Usage(scale))["uses"]!.AsArray().Any(x=>x!["id"].S()==id&&x["reason"].S()=="current"),"Lost right caller");
                            Console.WriteLine("SPLIT r4 opposite calls, r5 Undo, r6 new approval, r7 owner Save, both roots in use");
                        }else{
                            if(swap){
                                var partial=await Usage(offset);
                                That(partial["uses"]!.AsArray().Single(x=>x!["id"].S()==button)!["reason"].S()=="retained","Unrelated target did not retain history");
                                await p.Click(Q("#mcp-panel-close"));await OpenLayout(p,button);
                                await p.Click(In(Q("[data-call-edit='"+button+"']")));
                                await p.Wait(input+"?.value==='4'");await p.Fill(input,"2");await p.Click(In(Q("#widget-call-apply")));
                                await p.Wait(In("layoutDirty().length===1&&!$('layout-save').disabled"));await p.Click(In(Q("#layout-save")));
                                await p.Wait(model+".info.revision===8&&"+In("!layoutDirty().length"));
                                await p.Click(In(Q("#layout-close")));await p.Click(Q("#mcp-toggle"));
                                That(Frames(store).Last().Commit["WorkerOrigin"]==null,"User Save required approval");
                                await CheckReason("superseded",8,false);
                            }
                            await Decide("withdraw",swap?9:8);
                            That((await Usage("Confectory.IntegerRange"))["parents"]!.AsArray().Count==1,"Wrong remaining parent");
                            await c.Tool("workspace_inspect",Inspect(swap?9:8,fnId),true);
                            Console.WriteLine(swap?"SWAP paired r4, Undo r5, paired r6, owner edits r7/r8, Offset withdrawn r9":"IMPACT owner Undo r5, preview/reapprove r6, exact same field user Save r7 superseded r6 inverse, r8 withdrew Offset only");
                        }
                    }else await Decide("withdraw",3);
                    That((await Find(offset))["direct"]!.GetValue<bool>()==split&&(await Find(scale))["direct"]!.GetValue<bool>()&&
                         (await Find("Confectory.IntegerRange"))["required"]!.GetValue<bool>(),"Shared dependency removed");
                    Console.WriteLine(split?"SPLIT both Apply IDs, two direct packs retained, one common dependency":"SET two Apply IDs, one shared dependency, invalid version/duplicate/missing/conflicting/old rejected. r2 both, withdrew only Offset");
                }else{
                var again=await Ask(1);
                await Decide("approve",2);await Refuse(again);
                That((await Details())["direct"]!.GetValue<bool>(),"Not active");
                var leaf=await c.Tool("workspace_list",new{scopeId,projectId,packs=true,query="FileStream"});
                That(leaf["packs"]!.AsArray().Single()!["status"].S()=="dependency","Missing transitive dependency");
                Console.WriteLine("PACK reconnect invalidated ticket, ResourceTypes schema direct, FileStream and ProjectResources transitive");
                await Decide("withdraw",3);
                That(!(await Details())["direct"]!.GetValue<bool>(),"Still active");
                var settings=await p.Eval("request('/home/settings?id=screens')");
                That(settings!["packs"]!.AsArray().Single(r=>r!["namespace"].S()==pack)!["required"]!.GetValue<bool>()==false,"Still required");
                }
                if(!swap){await Ask(impact?8:3);await Decide("approve",impact?9:4);}
                That(Frames(store).Count==(split?7:impact?9:4),"Partial or duplicate configuration");
                Console.WriteLine("PACK read-only, version, unsupported target, stale, duplicate, peer, reject, enable, withdraw and approval");
            }
            async Task Review(string id){
                await p.Wait("!"+model+".mcpSending");await p.Click(Q("#mcp-refresh"));
                await p.Wait("!"+model+".mcpSending&&"+model+".mcpState.proposals.some(x=>x.task==="+J(id)+")");
                await p.Fill(Q("#mcp-proposals"),id);await p.Wait("!"+Q("#mcp-review-open")+".disabled");
                await p.Click(Q("#mcp-review-open"));
                await p.Wait(model+".workerReview?.task==="+J(id)+"&&"+model+".workerReview.mcp&&!"+Q("#worker-review")+".hidden");
            }
            if(!swap)await MediaChecks();
            async Task MediaChecks()
            {
            int delta=impact?8:optional?3:0;
            var none=await c.Tool("workspace_list",query);
            That(none["links"]!.AsArray().Count==0,"Unapproved catalog");
            async Task Grant(string code,string file,string id,string function=fn,string pin="asset"){
                if(!(await p.Eval(Q("#media-panel")+".open"))!.GetValue<bool>())await p.Click(Q("#media-panel summary"));
                await p.Fill(Q("#media-code"),code);await p.Click(Q("#media-load"));await p.Wait("!"+model+".mediaBusy");
                var note=await p.Eval(Q("#media-status")+".textContent");
                That((await p.Eval(Q("#media-source")+".options.length"))!.I()>=2,"Missing media choices "+note);
                await p.Fill(Q("#media-source"),file);
                var options=(await p.Eval(Q("#media-slot")+".textContent")).S();
                That(!options.Contains("LinuxOnly")&&!options.Contains("WrongInput"),"Unsupported target or input offered");
                string key=(await p.Eval("[..."+Q("#media-slot")+".options].find(x=>x.text.startsWith("+J(id+" / ")+")&&x.text.includes("+J(function)+")&&x.text.includes("+J("("+pin+")")+"))?.value??'missing'")).S();
                if(pin=="")key=(await p.Eval("[..."+Q("#media-slot")+".options].find(x=>x.text.startsWith("+J(id+" / Image")+"))?.value??'missing'")).S();
                That(key!="missing","Missing slot "+id+" "+note+" "+await p.Eval(Q("#media-slot")+".textContent"));
                await p.Fill(Q("#media-slot"),key);await p.Click(Q("#media-allow"));await p.Wait("!"+model+".mediaBusy");
                That((await p.Eval(Q("#media-status")+".textContent")).S().Contains("제안 허용"),"Grant failed");
            }

            async Task<string> Link(){
                var code=(await c.Tool("workspace_list",query))["code"].S();
                await Grant(code,image,button);
                var response=await c.Tool("workspace_list",new{scopeId,projectId,media=true,query=fn});
                var row=response["links"]!.AsArray().Single()!;
                var contract=row["slot"]!["function"]!;
                That(contract["parameter"].S()=="asset"&&contract["id"].S()==fn&&contract["targets"]!["linux"].S()=="linux"&&
                    row["source"]!["hash"].S()==Hash(red)&&!response.ToJsonString().Contains(other),"Wrong grant");
                return row["link"].S();
            }
            var key=await Link();
            Console.WriteLine("REFERENCE Linux-only and incompatible parameter absent from Home choices");
            var plan=new{scopeId,projectId,links=new[]{key}};
            await peer.Tool("workspace_stage_media",plan,error:true);
            await c.Tool("workspace_stage_media",new{scopeId,projectId,links=new[]{key,key}},error:true);
            var pending=(await c.Tool("workspace_stage_media",plan))["task"].S();
            await p.Click(Q("#media-clear"));await p.Wait("!"+model+".mediaBusy");
            That((await p.Eval("request('/home/mcp/review',"+J(new{id=projectId,task=pending,approve=true})+").then(()=>200,e=>e.status)")).I()==409,"Revoked proposal");
            string pendingId=(await c.Tool("workspace_stage_media",new{scopeId,projectId,links=new[]{await Link()}}))["task"].S();
            await p.Click(Q("#resource-toggle"));await p.Wait(model+".resourceOpen");
            await Import("new","other.png",PicturePng(0,255,0),3);
            await p.Click(Q("#resource-close"));await p.Click(Q("#mcp-toggle"));await p.Wait(model+".mcpState?.active");
            That((await c.Tool("workspace_list",query))["links"]!.AsArray().Count==0&&
                !(await c.Tool("workspace_changes",new{scopeId,projectId,task=pendingId}))[0]!["review"]!["current"]!.GetValue<bool>(),"Stale resource grant active");
            That((await p.Eval("request('/home/mcp/review',"+J(new{id=projectId,task=pendingId,approve=true})+").then(()=>200,e=>e.status)")).I()==409,"Stale approval");
            if(!(await p.Eval(Q("#media-panel")+".open"))!.GetValue<bool>())await p.Click(Q("#media-panel summary"));

            Console.WriteLine("REFERENCE same-name / revoked / peer / duplicate / stale approval refused");
            async Task Bind(int revision){
                var link=await Link();
                var task=(await c.Tool("workspace_stage_media",new{scopeId,projectId,links=new[]{link}}))["task"].S();
                That((await peer.Tool("workspace_changes",new{scopeId,projectId,task})).AsArray().Count==0,"Peer read");
                await Review(task);
                string review=(await p.Eval(Q("#worker-group-review")+".textContent")).S();
                That(review.Contains(fn)&&review.Contains(Hash(red))&&review.Contains(image),"Incomplete review");
                await p.Click(Q("#worker-approve"));await p.Wait(model+".info.revision==="+revision);
                var call=Frames(store).Last().Commit["Changes"]!.AsArray().Single()!["Value"]!;
                That(call["$ref"].S()==fn&&call["arguments"]![0]!["resource"]!["id"].S()==image,"Wrong Action");
                await peer.Tool("workspace_read",new{scopeId,projectId,id=button,field="Action"},error:true);
                That(!(await peer.Tool("workspace_list",new{scopeId,projectId})).ToJsonString().Contains(Hash(red)),"Peer hash leaked");
            }
            await Bind(2+delta);
            if(optional){
                await p.Click(Q("#mcp-refresh"));
                await p.Wait(model+".mcpState.packUse?.retained===true");
                That((await p.Eval("request('/home/mcp/pack',{id:'screens',operation:'withdraw',proof:"+model+".mcpState.packUse.packs.find(x=>x.retained).proof}).then(()=>200,e=>e.status)")).I()==409,"Dependency removed");
                if(impact){
                    var limited=await peer.Tool("workspace_list",new{scopeId,projectId,packs=true,pack,usage=true});
                    That(limited["restricted"]!.GetValue<bool>()&&!limited.ToJsonString().Contains(image)&&!limited.ToJsonString().Contains(Hash(red)),"Media leak");
                    await c.Tool("workspace_inspect",new{scopeId,projectId,id=button,bindingRevision=10,alternatives=true},true);
                    await p.Wait("!"+model+".mcpSending&&"+Q("#pack-use")+".textContent.includes('관리 자료')");
                    That((await p.Eval(Q("#pack-use")+".textContent")).S().Contains(image),"Missing confirmed media edge");
                    Console.WriteLine("IMPACT owner media notice, other client receives no private asset ID/hash");
                }
                Console.WriteLine("PACK confirmed caller retained, unsafe withdrawal blocked");
            }
            string undo=In(Q("[data-call-undo='"+(2+delta)+"']"));
            await p.Click(In(Q("#history-toggle")));await p.Wait(undo);await p.Click(undo);
            await p.Wait(model+".info.revision==="+(3+delta));
            var prior=Frames(store).Last().Commit["Changes"]!.AsArray().Single()!["Value"]!;
            That(prior["$ref"].S()==ns+"Boost","Wrong previous function");
            var exact=Frames(store).ElementAt(1+delta).Commit["Changes"]!.AsArray().Single()!["Value"]!;
            var saved=await c.Tool("workspace_read",new{scopeId,projectId,id=button,field="Action"});
            foreach(var format in new[]{"png","wav"}){
                exact["arguments"]![0]!["resource"]!["format"]=format;
                await c.Tool("workspace_stage",new{scopeId,projectId,revision=3+delta,changes=new[]{new{id=button,field="Action",version=saved["version"].I(),value=exact}}},error:true);
            }
            await Bind(4+delta);
            if(mixed){
                await p.Wait(In("!historyBusy"));await p.Click(In("$('history').hidden?$('history-toggle'):$('history-refresh')"));
                await p.Wait(In(Q("[data-call-undo='4']")));await p.Click(In(Q("[data-call-undo='4']")));
                await p.Wait(model+".info.revision===5");
                await p.Click(In(Q("#history-toggle")));
                await p.Click(Q("#resource-toggle"));await p.Wait(model+".resourceOpen");
                var first=await Import("short","sound.wav",Wave(4),4);
                clip=await Import("long","sound.wav",longClip,5);
                await p.Click(Q("#resource-close"));await p.Click(Q("#mcp-toggle"));await p.Wait(model+".mcpState?.active");
                const string advance="Confectory.ResourceInspection::Advance",infoFn="Confectory.ResourceInspection::MediaInfo",
                    right=ns+"Widget__Board__Right",counter=ns+"Widget__State___Counter",active=ns+"Widget__State___Enabled";
                async Task Accept(string task,int revision){
                    await Review(task);await p.Click(Q("#worker-approve"));await p.Wait(model+".info.revision==="+revision);
                }
                async Task<JsonNode> Widget()=>(await c.Tool("workspace_list",new{scopeId,projectId}))["widget"]!;
                foreach(var (id,type,initial,r) in new[]{("Counter","int",(object)0,5),("Enabled","bool",(object)true,6)}){
                    var rootId=(await Widget())["createState"]!["root"].S();
                    var task=(await c.Tool("workspace_stage_state",new{scopeId,projectId,revision=r,root=rootId,id,label=id,type,initial}))["task"].S();
                    await Accept(task,r+1);
                }
                async Task<string> Permit(NativeMcpClient agent,string src,string dest,string name,string pin){
                    var pairing=(await agent.Tool("workspace_list",query))["code"].S();
                    await Grant(pairing,src,dest,name,pin);
                    var links=(await agent.Tool("workspace_list",new{scopeId,projectId,media=true,query=name}))["links"]!.AsArray();
                    var edge=links.Single(x=>x!["slot"]!["function"]!["parameter"].S()==pin)!;
                    That(edge["source"]!["id"].S()==src&&edge["slot"]!["function"]!["contract"]!["outputs"]!.AsArray().Count==1,"Wrong contract or ID");
                    return edge["link"].S();
                }
                JsonNode Latest()=>Frames(store).Last().Commit["Changes"]!.AsArray().Single()!["Value"]!;
                object Args(object step,string dest)=>new{arguments=new object[]{new{name="position",source=counter},new{name="step",literal=step}},
                    outputs=new[]{new{name="remaining",state=dest}},enabledWhen=active};
                const string stage="workspace_stage_media";
                // No caller IDs, paths or resource names in the initial request.
                async Task<string> SelectProjectSource(NativeMcpClient agent,bool second,bool partial=false){
                    int revision=second?8:7;
                    string label=second?"확인":"앞으로",function=second?infoFn:advance;
                    const string purpose="작업 화면에서 음원 표본 수를 확인합니다";
                    var result=await agent.Tool("workspace_list",new{scopeId,projectId,goal=label+" 버튼에 자료 기능을 연결해 줘"});
                    var hit=result["matches"]!.AsArray().Single()!;
                    That(result["revision"].I()==revision&&hit["label"].S()==label&&hit["initial"]!.GetValue<bool>(),"Plain Action not discovered");
                    var id=hit["id"].S();
                    var request=new{scopeId,projectId,media=true,forCaller=id,bindingRevision=revision};
                    var data=await agent.Tool("workspace_list",request);
                    var offer=data["options"]!.AsArray().Single(x=>x!["function"]!["id"].S()==function)!;
                    var contract=offer["function"]!;
                    int count=second&&partial?2:1;
                    That(offer["initial"]!.GetValue<bool>()&&offer["missing"]!.AsArray().Count==count&&
                        contract["contract"]!["inputs"]!.AsArray().Single(x=>x!["name"].S()=="clip")!["format"].S()=="wav"&&
                        contract["packVersion"].S()=="1"&&!data.ToJsonString().Contains("LinuxOnly")&&!data.ToJsonString().Contains("WrongInput"),"Wrong public requirements");
                    string token=offer["offer"].S();
                    var ask=new{scopeId,projectId,requestAccess=new[]{token},purpose};
                    await agent.Tool(stage,new{scopeId,projectId,requestAccess=new[]{token}},true);
                    await agent.Tool(stage,new{scopeId,projectId,requestAccess=new[]{token},purpose,source=first},true);
                    await agent.Tool(stage,new{scopeId,projectId,requestAccess=new[]{token},purpose=" "},true);
                    await (partial?c:peer).Tool(stage,ask,true);
                    var ticket=await agent.Tool(stage,ask);
                    var receipt=ticket["ticket"].S();
                    string body=result.ToJsonString()+data.ToJsonString()+ticket.ToJsonString();
                    foreach(var secret in new[]{image,other,clip,first,Hash(red),Hash(Wave(4)),"same.png","sound.wav"})
                        That(!body.Contains(secret),"Private data before consent");
                    That(ticket["requested"].I()==count&&ticket["reused"].I()==(second&&!partial?1:0)&&
                        (await agent.Tool(stage,ask))["ticket"].S()==receipt,"Missing rows or duplicate");
                    string area="[data-access='"+receipt+"'] ";
                    string Row(string selector)=>Q(area+selector);
                    await p.Wait("!"+model+".mcpSending&&!"+model+".mediaBusy");await p.Click(Q("#mcp-refresh"));
                    var load=Row("[data-grant=load]");var allow=Row("[data-grant=selected]");
                    await p.Wait("!"+model+".mcpSending&&"+load+"&&"+allow+".disabled");
                    string note=(await p.Eval(Row("h3")+".parentElement.textContent")).S();
                    That(note.Contains(label)&&note.Contains(purpose)&&note.Contains("WAV")&&!note.Contains("sound.wav"),"Missing Home explanation");
                    var select=Row("select[data-pin=clip]");
                    await p.Click(load);await p.Wait("!"+select+".disabled");
                    That((await p.Eval(select+".value")).S()==""&&(await p.Eval(select+".options.length")).I()==3&&
                        !(await p.Eval(select+".textContent.includes('same.png')"))!.GetValue<bool>(),"Ineligible or preselected media");
                    await p.Fill(select,first);
                    That(!(await p.Eval(allow+".disabled"))!.GetValue<bool>(),"No source selection");
                    var hostTicket=await p.Eval(model+".mcpState.mediaRequests.find(t=>t.ticket==="+J(receipt)+")");
                    var rows=hostTicket!["rows"]!.AsArray();
                    var key=rows.Single(x=>x!["parameter"].S()=="clip")!["key"].S();
                    async Task DenyPicks(string[] selected,object[] picks){
                        That((await p.Eval("request('/home/mcp/media',"+J(new{id=projectId,operation="decideAccess",ticket=receipt,selected,picks})+
                            ").then(()=>200,e=>e.status)")).I()==409,"Invalid initial source accepted");
                    }
                    await DenyPicks([key],[new{key,source=image,hash=Hash(red)}]);
                    await DenyPicks([key],[new{key,source=first,hash=Hash(longClip)}]);
                    await DenyPicks([key],[]);
                    if(partial){
                        var pic=rows.Single(x=>x!["parameter"].S()=="picture")!["key"].S();
                        await DenyPicks([key,pic],[new{key,source=first,hash=Hash(Wave(4))},new{key=pic,source=first,hash=Hash(Wave(4))}]);
                    }
                    That((await agent.Tool("workspace_list",query))["links"]!.AsArray().Count==(second&&!partial?1:0),"Selection or malformed pick wrote a grant");
                    await p.Click(allow);await p.Wait("!"+model+".mediaBusy&&!"+allow);
                    var after=await agent.Tool("workspace_list",query);
                    var edge=after["links"]!.AsArray().Single(x=>x!["slot"]!["function"]!["parameter"].S()=="clip")!;
                    That(edge["source"]!["id"].S()==first&&!after.ToJsonString().Contains(clip)&&!after.ToJsonString().Contains(other)&&
                        (await agent.Tool(stage,ask))["status"].S()==(partial?"partial":"ready"),"Wrong issued link");
                    await DenyPicks([key],[new{key,source=first,hash=Hash(Wave(4))}]);
                    var link=edge["link"].S();
                    if(partial){
                        That(!after.ToJsonString().Contains(image),"Denied PNG was disclosed");
                        await agent.Tool(stage,new{scopeId,projectId,links=new[]{link},binding=new{outputs=new[]{new{name="width",state=counter}}}},true);
                        await p.Click(Row("[data-grant=revoke]"));await p.Wait("!"+model+".mediaBusy&&!"+Row("[data-grant=revoke]"));
                        That((await agent.Tool("workspace_list",query))["links"]!.AsArray().Count==0,"Revocation failed");
                    }
                    That(Frames(store).Count==revision,"Access request changed project");
                    Console.WriteLine($"CHOOSE {label} initial r{revision}, missing {count}, exact project WAV from same-name pair, no private catalog, {(partial?"partial then withdrawn":"approved")}");
                    return link;
                }
                var pair=new{outputs=new[]{new{name="width",state=counter}}};
                JsonNode before=null!;
                if(initialGroup){
                    async Task ConnectBoth(int revision,bool onlyRight){
                        var goal=await c.Tool("workspace_list",new{scopeId,projectId,goal="앞으로와 확인에 자료 기능 연결"});
                        That(goal["revision"].I()==revision&&goal["matches"]!.AsArray().Count==2,"Missing initial buttons");
                        async Task<string> Select(string label,string functionId){
                            var id=goal["matches"]!.AsArray().Single(x=>x!["label"].S()==label)!["id"].S();
                            var contract=await c.Tool("workspace_list",new{scopeId,projectId,media=true,forCaller=id,bindingRevision=revision});
                            var match=contract["options"]!.AsArray().Single(x=>x!["function"]!["id"].S()==functionId)!;
                            That(match["initial"]!.GetValue<bool>()&&!contract.ToJsonString().Contains(image)&&!contract.ToJsonString().Contains(clip),"Private initial catalog");
                            return match["offer"].S();
                        }
                        var leftToken=await Select("앞으로",advance);
                        var rightToken=await Select("확인",infoFn);
                        var existing=await Permit(c,image,right,infoFn,"picture");
                        bool revokeLeft=revision==9;
                        if(revokeLeft)await Permit(c,clip,right,infoFn,"clip");
                        const string purpose="이동과 확인에 사용할 음원을 지정해 주세요";
                        var ask=new{scopeId,projectId,requestAccess=new[]{rightToken,leftToken},purpose};
                        await peer.Tool(stage,ask,true);
                        await c.Tool(stage,new{scopeId,projectId,requestAccess=new[]{leftToken,leftToken},purpose},true);
                        var ticket=await c.Tool(stage,ask);
                        That(ticket["requested"].I()==(revokeLeft?1:2)&&ticket["reused"].I()==(revokeLeft?2:1),"Previous grant not reused");
                        string area="[data-access='"+ticket["ticket"].S()+"'] ";
                        string Row(string selector)=>Q(area+selector);
                        string Pin(string id)=>Row("select[data-caller='"+id+"'][data-pin=clip]");
                        await p.Wait("!"+model+".mcpSending&&!"+model+".mediaBusy");await p.Click(Q("#mcp-refresh"));
                        await p.Wait("!"+model+".mcpSending&&"+Row("[data-grant=load]"));
                        await p.Click(Row("[data-grant=load]"));await p.Wait("!"+Pin(button)+".disabled");
                        if(!revokeLeft)await p.Fill(Pin(right),clip);
                        await p.Fill(Pin(button),first);
                        await p.Click(Row("[data-grant=selected]"));await p.Wait("!"+model+".mediaBusy&&!"+Row("[data-grant=selected]"));
                        var approved=(await c.Tool("workspace_list",query))["links"]!.AsArray();
                        string Link(string id,string file)=>approved.Single(x=>x!["slot"]!["id"].S()==id&&x["source"]!["id"].S()==file)!["link"].S();
                        var links=new[]{Link(right,clip),existing,Link(button,first)};
                        var l=new{id=button,functionId=advance,binding=Args(2,counter)};
                        var r=new{id=right,functionId=infoFn,binding=new{outputs=new[]{new{name="width",state=counter}}}};
                        object Plan(object left,object target,string[] tokens,bool preview=false)=>new{scopeId,projectId,links=tokens,bindings=new[]{target,left},preview};
                        if(revokeLeft){
                            var withdrawn=(await c.Tool(stage,Plan(l,r,links)))["task"].S();
                            await p.Click(Row("[data-grant=revoke]"));await p.Wait("!"+model+".mediaBusy&&!"+Row("[data-grant=revoke]"));
                            var keep=(await c.Tool("workspace_list",query))["links"]!.AsArray();
                            That(keep.Count==2&&keep.All(x=>x!["slot"]!["id"].S()==right),"Unrelated grants were changed");
                            foreach(var selected in new[]{new[]{1},new[]{0,1}})
                                That((await p.Eval("request('/home/mcp/review',"+J(new{id=projectId,task=withdrawn,approve=true,selected})+").then(()=>200,e=>e.status)")).I()==409,"Invalidated batch leaked a partial approval");
                            await c.Tool(stage,Plan(l,r,links),true);
                            links[2]=await Permit(c,first,button,advance,"clip");
                            That((await c.Tool("workspace_changes",new{scopeId,projectId,task=withdrawn})).AsArray().Count==0
                                &&(await p.Eval("request('/home/mcp/review',"+J(new{id=projectId,task=withdrawn,approve=true,selected=new[]{1}})+").then(()=>200,e=>e.status)")).I()==409
                                &&Frames(store).Count==revision,"New grant revived old plan");
                            Console.WriteLine("INITIAL one grant withdrawn, other two retained, original batch refused even for intact selection and after new grant");
                        }
                        object mapped=r;
                        if(jointMedia){
                            var code=(await c.Tool("workspace_list",query))["code"].S();
                            await Grant(code,image,button,"","");
                            await Grant(code,onlyRight?other:image,right,"","");
                            var all=(await c.Tool("workspace_list",query))["links"]!.AsArray();
                            string Direct(string id)=>all.Single(x=>x!["slot"]!["id"].S()==id&&x["slot"]!["field"].S()=="Image")!["link"].S();
                            string leftField=Direct(button),rightField=Direct(right);
                            links=[..links,rightField,leftField];
                            object CopyField(string token,string parameter="picture")=>new{r.id,r.functionId,r.binding,fromFields=new[]{new{parameter,link=token}}};
                            mapped=CopyField(leftField);
                            await c.Tool(stage,Plan(l,CopyField(existing),links,true),true);
                            await c.Tool(stage,Plan(l,CopyField(leftField,"clip"),links,true),true);
                            if(onlyRight)await c.Tool(stage,Plan(l,CopyField(rightField),links,true),true);
                            await c.Tool(stage,Plan(l,mapped,links[..^1],true),true);
                        }
                        var plan=Plan(l,mapped,links);
                        await peer.Tool(stage,plan,true);
                        await c.Tool(stage,Plan(l,l,links),true);
                        await c.Tool(stage,Plan(l,r,links[1..]),true);
                        await c.Tool(stage,Plan(l,r,[links[0],links[1],links[0]]),true);
                        await c.Tool(stage,Plan(l,new{id=right,functionId=advance,r.binding},links),true);
                        await c.Tool(stage,Plan(l,new{id=right,functionId=infoFn,binding=new{outputs=new[]{new{name="width",state=active}}}},links),true);
                        await c.Tool(stage,Plan(new{id=button,functionId=advance,binding=Args(false,counter)},r,links),true);
                        var preview=await c.Tool(stage,Plan(l,mapped,links,true));
                        if(jointMedia){
                            var units=preview["units"]!.AsArray().Select(x=>x!["unit"].I()).ToArray();
                            That(units.Length==4&&units.Distinct().Count()==3&&units[1]==units[2],"Wrong preflight dependency set");
                        }
                        That(preview["validated"]!.GetValue<bool>()&&!preview["staged"]!.GetValue<bool>()&&preview["selected"]!.AsArray().Count==(jointMedia?5:3)&&
                            !preview.ToJsonString().Contains(clip)&&Frames(store).Count==revision,"Preview changed state");
                        var task=(await c.Tool(stage,plan))["task"].S();
                        That((await peer.Tool("workspace_changes",new{scopeId,projectId,task})).AsArray().Count==0,"Other client saw initial proposal");
                        await Review(task);
                        string Box(int i)=>Q("#worker-group-review input[data-worker-index='"+i+"']");
                        await p.Wait(Box(1)+"&&"+Q("#worker-approve")+".disabled");
                        var text=(await p.Eval(Q("#worker-group-review")+".textContent")).S();
                        That(text.Contains("앞으로")&&text.Contains("확인")&&text.Contains(advance)&&text.Contains(infoFn)&&text.Contains("remaining")&&text.Contains("width"),"Incomplete owner review");
                        async Task Invalid(int[]? selected){
                            That((await p.Eval("request('/home/mcp/review',"+J(new{id=projectId,task,approve=true,selected})+").then(()=>200,e=>e.status)")).I()==409,"Invalid selection approved");
                        }
                        await Invalid(null);await Invalid([]);await Invalid([1,1]);await Invalid([0,2]);
                        if(!onlyRight)await p.Click(Box(0));
                        if(jointMedia){
                            await Invalid([1]);await Invalid([2]);await Invalid([0,1,3]);
                            That(text.Contains("함께 복사")&&text.Contains("Image"),"Hidden field dependency");
                        }
                        await p.Click(Box(1));
                        if(jointMedia){
                            await p.Wait(Box(2)+".checked&&!"+Box(3)+".checked");
                            await p.Click(Box(2));await p.Wait("!"+Box(1)+".checked");await p.Click(Box(1));
                            if(revision==9)await p.Click(Box(3));
                        }
                        if(revision==9){
                            // Delay delivery of the real response only. Home and the journal
                            // still see the actual commit independently of the editor window.
                            await p.Eval(In("""
                                (()=>{
                                  const original=window.fetch;
                                  window.undoProbe={start:performance.now(),requests:[]};
                                  window.fetch=async function(url,...args){
                                    const r=await original.call(this,url,...args);
                                    if(String(url).endsWith('/api/submit')&&!undoProbe.held){
                                      undoProbe.held=true;undoProbe.status=r.status;
                                      await new Promise(resolve=>undoProbe.release=resolve);
                                    }
                                    if(/\/api\/(propose|table-undo|submit)\b/.test(String(url)))
                                      undoProbe.requests.push([String(url).split('/').pop().split('?')[0],r.status]);
                                    return r;
                                  };
                                  undoProbe.stop=()=>{window.fetch=original;undoProbe.release()};
                                  return true;
                                })()
                                """));
                        }
                        await p.Click(Q("#worker-approve"));await p.Wait(model+".info.revision==="+(revision+1));
                        if(revision==9){
                            await p.Wait(In("undoProbe.held&&workerGroup?.sent&&!historyBusy"));
                            await p.Click(In("$('history').hidden?$('history-toggle'):$('history-refresh')"));
                            string early=In(Q(jointMedia?"[data-media-undo='10']":"[data-call-undo='10']"));
                            await p.Wait(early);
                            Console.WriteLine("EARLY status before click "+(await p.Eval(In("JSON.stringify([undoProbe.status,Math.round(performance.now()-undoProbe.start),!!workerGroup,$('history-status').textContent])"))).S());
                            That((await p.Eval(early+".disabled&&"+early+".textContent.includes('저장 응답 대기')"))!.GetValue<bool>(),"Undo offered during pending response");
                            That(Frames(store).Count==10,"Overlapping inverse");
                            await p.Eval(In("undoProbe.stop();true"));
                            await p.Wait(In("!workerGroup")+"&&!"+early+".disabled");
                            That((await p.Eval(In("!undoProbe.requests.some(r=>r[0]==='table-undo')")))!.GetValue<bool>(),"Unexpected automatic Undo");
                            Console.WriteLine("EARLY r10 disabled until real submit response delivered, then enabled; no inverse sent");
                            await p.Click(In("$('history-toggle')"));
                        }
                        var commit=Frames(store).Last().Commit;
                        var changes=commit["Changes"]!.AsArray();
                        int direct=jointMedia?(revision==9?2:1):0;
                        That(changes.Count==(onlyRight?1:2)+direct&&commit["WorkerOrigin"]!["Task"].S()==task,"Wrong batch provenance");
                        if(jointMedia){
                            var fields=changes.Where(x=>x!["Target"]!["FieldId"].S()=="Image").ToArray();
                            That(fields.Length==direct&&fields.All(x=>JsonNode.Parse(x!["Value"].S())!["id"].S()==image)&&
                                fields.Any(x=>x!["Target"]!["ObjectId"].S()==button),"Wrong property or unselected field");
                            Console.WriteLine($"JOINT r{revision+1} fields {direct}/2, actions {changes.Count-direct}/2; exact linked source and other choices independent");
                        }
                        var calls=changes.Where(x=>x!["Target"]!["FieldId"].S()=="Action").ToDictionary(x=>x!["Target"]!["ObjectId"].S(),x=>x!["Value"]!);
                        That(calls[right]["$ref"].S()==infoFn&&calls[right]["arguments"]![0]!["resource"]!["id"].S()==image&&
                            calls[right]["arguments"]![1]!["resource"]!["id"].S()==clip&&calls[right]["outputs"]![0]!["state"].S()==counter,"Right grant mismatch");
                        if(!onlyRight)That(calls[button]["$ref"].S()==advance&&calls[button]["arguments"]![0]!["resource"]!["id"].S()==first&&
                            calls[button]["arguments"]![2]!["literal"].I()==2&&calls[button]["enabledWhen"].S()==active,"Left mapping mismatch");
                        var receipt=(await c.Tool("workspace_changes",new{scopeId,projectId,task})).AsArray().Single()!["review"]!;
                        That(receipt["confirmedRevision"].I()==revision+1&&receipt["complete"]!.GetValue<bool>()==(jointMedia?revision==9:!onlyRight)&&
                            receipt["appliedFields"]!.AsArray().Select(x=>(x!["id"].S(),x["field"].S())).SequenceEqual(changes.Select(x=>(x!["Target"]!["ObjectId"].S(),x["Target"]!["FieldId"].S())))&&!receipt.ToJsonString().Contains(image),"Inaccurate selected receipt");
                        await Invalid([0]);await c.Tool(stage,plan,true);
                        Console.WriteLine($"INITIAL r{revision+1} selected {changes.Count}/{(jointMedia?4:2)}, approved only owner choices, exact receipt and no replay");
                    }
                    async Task Inverse(int revision,int count){
                        // Parent revision, submit acknowledgement and open document updates
                        // travel independently. Wait for the editable state before the next action.
                        var keys=count==1?new[]{right}:new[]{button,right};
                        await p.Wait(In("!historyBusy&&!workerGroup&&"+J(keys)+".every(id=>!documents.has(id)||documents.get(id).fields.get('Action').saved.value.$ref===(id==="+J(right)+"?"+J(infoFn)+":"+J(advance)+"))"));
                        await p.Click(In("$('history').hidden?$('history-toggle'):$('history-refresh')"));
                        string link=In(Q("[data-"+(jointMedia?"media":"call")+"-undo='"+revision+"']"));
                        await p.Wait(link);await p.Click(link);
                        try { await p.Wait(model+".info.revision==="+(revision+1)); }
                        catch {
                            Console.WriteLine("INITIAL Undo diagnostic "+(await p.Eval(In("JSON.stringify({status:$('history-status').textContent,busy:historyBusy,session:connected,group:workerGroup?.sent,docs:Array.from(documents,([id,row])=>{const f=row.fields.get('Action');return f?[id,f.saved.version,f.dirty,!!f.pending,!!f.incoming,available(f),!!f.workerGroupLock]:null}).filter(Boolean)})"))).S()+" journal "+Frames(store).Count);
                            throw;
                        }
                        var changes=Frames(store).Last().Commit["Changes"]!.AsArray();
                        That(changes.Count==count*(jointMedia?2:1)&&changes.All(x=>x!["Target"]!["FieldId"].S()=="Image"?
                            x["Value"].S()=="":x["Value"]!["$ref"].S()==ns+(x["Target"]!["ObjectId"].S()==right?"Triple":"Boost")),"Initial Undo mismatch");
                        if(jointMedia)Console.WriteLine($"JOINT r{revision+1} Undo restored {changes.Count} exact fields");
                        await p.Click(In(Q("#history-toggle")));
                        Console.WriteLine($"INITIAL r{revision+1} Undo restored {count} original calls");
                    }
                    await ConnectBoth(7,true);await Inverse(8,1);
                    await ConnectBoth(9,false);await Inverse(10,2);
                    await ConnectBoth(11,false);
                }else{
                    string a=transfer?await SelectProjectSource(c,false):await Permit(c,first,button,advance,"clip");
                    foreach(var invalid in new[]{Args(false,counter),Args(2,ns+"Widget__Board"),Args(2,active)})
                        await c.Tool(stage,new{scopeId,projectId,links=new[]{a},binding=invalid},error:true);
                    await Accept((await c.Tool(stage,new{scopeId,projectId,links=new[]{a},binding=Args(2,counter)}))["task"].S(),8);
                    if(transfer)await SelectProjectSource(peer,true,true);
                    var png=await Permit(c,image,right,infoFn,"picture");
                    var catalog=(await c.Tool("workspace_list",query));
                    var bad=catalog["links"]!.AsArray().Single()!;
                    That((await p.Eval("request('/home/mcp/media',"+J(new{id=projectId,operation="allow",code=catalog["code"].S(),revision=8,resourceRevision=5,
                        source=image,hash=Hash(red),objectId=right,field="Action",version=bad["slot"]!["version"].I(),functionId=infoFn,parameter="clip"})+
                        ").then(()=>200,e=>e.status)")).I()==409,"Granted PNG to WAV pin");
                    var wav=transfer?await SelectProjectSource(c,true):await Permit(c,first,right,infoFn,"clip");
                    await c.Tool(stage,new{scopeId,projectId,links=new[]{png},binding=pair},error:true);
                    await c.Tool(stage,new{scopeId,projectId,links=new[]{png,png},binding=pair},error:true);
                    await Accept((await c.Tool(stage,new{scopeId,projectId,links=new[]{wav,png},binding=pair}))["task"].S(),9);
                    before=Latest().DeepClone();
                    Console.WriteLine("MIXED typed scalar + named out / two resources in reversed grant order / missing, duplicate and wrong state refused");
                    var patch=await Permit(peer,clip,right,infoFn,"clip");
                    await peer.Tool(stage,new{scopeId,projectId,links=new[]{patch},binding=pair},error:true);
                    var proposal=(await peer.Tool(stage,new{scopeId,projectId,links=new[]{patch}}))["task"].S();
                    string visible=(await peer.Tool("workspace_changes",new{scopeId,projectId,task=proposal})).ToJsonString();
                    That(!visible.Contains(image)&&!visible.Contains(first)&&!visible.Contains(Hash(red)),"Unapproved sibling or old resource exposed");
                    await Accept(proposal,10);
                    before["arguments"]![1]!["resource"]=Latest()["arguments"]![1]!["resource"]!.DeepClone();
                    That(JsonNode.DeepEquals(before,Latest())&&Latest()["arguments"]![1]!["resource"]!["id"].S()==clip,"Other pin changed");
                }
                int shift=initialGroup?2:0;
                var old=await Permit(c,clip,button,advance,"clip");
                var waiting=(await c.Tool(stage,new{scopeId,projectId,links=new[]{old}}))["task"].S();
                await OpenLayout(p);
                string Find(string selector)=>In(Q(selector));
                async Task Change(int revision){
                    await p.Click(Find("[data-call-edit='"+button+"']"));
                    var input=Find("[data-call-literal=step]");
                    await p.Wait(input+"?.value==='2'");
                    await p.Fill(input,"3");await p.Click(Find("#widget-call-apply"));
                    await p.Wait(In("layoutDirty().length===1&&!$('layout-save').disabled"));
                    await p.Click(Find("#layout-save"));
                    await p.Wait(model+".info.revision==="+revision+"&&"+In("!layoutDirty().length&&!$('layout-undo').disabled"));
                    That(Frames(store).Last().Commit["WorkerOrigin"]==null&&Latest()["arguments"]![2]!["literal"].I()==3,"Unexpected helper or value");
                }
                await Change(11+shift);
                That(!(await c.Tool("workspace_changes",new{scopeId,projectId,task=waiting}))[0]!["review"]!["current"]!.GetValue<bool>(),"Concurrent proposal still current");
                await p.Click(Find("#layout-undo"));await p.Wait(model+".info.revision==="+(12+shift)+"&&"+In("!layoutDirty().length"));
                That(Latest()["arguments"]![2]!["literal"].I()==2,"Literal Undo");
                await Change(13+shift);
                await p.Click(Find("#layout-close"));
                var priorArgs=Latest().DeepClone();
                async Task Patch(int revision){
                    var current=await Permit(c,clip,button,advance,"clip");
                    await Accept((await c.Tool(stage,new{scopeId,projectId,links=new[]{current}}))["task"].S(),revision);
                    var expect=priorArgs.DeepClone();
                    expect["arguments"]![0]!["resource"]=Latest()["arguments"]![0]!["resource"]!.DeepClone();
                    That(JsonNode.DeepEquals(expect,Latest())&&Latest()["arguments"]![0]!["resource"]!["id"].S()==clip,"Scalar, condition or out changed");
                }
                await Patch(14+shift);
                await p.Click(Find("#history-toggle"));await p.Wait(Find("[data-call-undo='"+(14+shift)+"']"));await p.Click(Find("[data-call-undo='"+(14+shift)+"']"));
                await p.Wait(model+".info.revision==="+(15+shift));
                That(JsonNode.DeepEquals(Latest(),priorArgs),"Media Undo");
                await Patch(16+shift);
                if(jointMedia){
                    await OpenLayout(p);
                    string field=Find("[data-layout-properties='"+button+"'] [data-layout-field='Image']");
                    await p.Wait(field+"?.value.includes("+J(image)+")&&!"+field+".disabled");
                    var blueChoice=J(new{id=other,hash=Hash(blue)});
                    string caption=Find("[data-layout-properties='"+button+"'] [data-layout-field='Text']");
                    void OwnerCheck(string picture,string text){
                        var entry=Frames(store).Last().Commit;
                        var rows=entry["Changes"]!.AsArray().ToDictionary(row=>row!["Target"]!["FieldId"].S(),row=>row!["Value"].S());
                        That(entry["WorkerOrigin"]==null&&rows.Count==2&&rows["Image"]==picture&&rows["Text"]==text,"Unexpected owner changes");
                    }
                    for(int i=0;i<2;i++){
                        // A single Image save takes the scalar path. Use an actual layout group for layout Undo.
                        await p.Fill(caption,"계속");await PickWidgetSource(p,field,blueChoice);
                        await p.Wait(In("layoutDirty().length===2&&!$('layout-save').disabled"));
                        await p.Click(Find("#layout-save"));
                        await p.Wait(model+".info.revision==="+(19+2*i)+"&&"+In("!layoutDirty().length&&!$('layout-undo').disabled"));
                        OwnerCheck(blueChoice,"계속");
                        if(i==0){
                            await p.Click(Find("#layout-undo"));
                            await p.Wait(model+".info.revision===20&&"+field+".value.includes("+J(image)+")");
                            OwnerCheck(J(new{id=image,hash=Hash(red)}),"앞으로");
                        }
                    }
                    await p.Click(Find("#layout-close"));
                    var blind=await peer.Tool("workspace_list",new{scopeId,projectId});
                    That(!blind.ToJsonString().Contains(other)&&!blind.ToJsonString().Contains(Hash(blue)),"Peer saw unrelated field");
                    Console.WriteLine("JOINT owner caption and same-name PNG edit r19, Undo r20, Save r21; other client cannot read field");
                }
                That(!(await Widget()).ToJsonString().Contains(clip),"Private reference in Widget list");
                Console.WriteLine("MIXED owner literal 2→3 / stale / Undo / two exact WAV changes / original PNG, guard, scalar and out intact r"+(16+shift));
                if(transfer){
                    const string move=pack+"::AdvanceMore",read=pack+"::MediaPlus";
                    var baseLeft=Latest().DeepClone();
                    async Task<string[]> Grants(){
                        string l=await Permit(c,clip,button,move,"sample");
                        string r=await Permit(c,image,right,read,"icon");
                        That(!(await p.Eval(Q("#media-slot")+".textContent")).S().Contains("WrongOrder"),"Wrong resource order");
                        var incomplete=await c.Tool("workspace_list",new{scopeId,projectId,media=true,query=read});
                        var need=incomplete["transferChecks"]!.AsArray().Single()!;
                        That(need["id"].S()==right&&need["to"].S()==read&&need["missing"]!.AsArray().Single().S()=="sample"&&
                            !incomplete.ToJsonString().Contains(clip)&&!incomplete.ToJsonString().Contains(Hash(longClip)),"Unapproved sibling or missing grant");
                        string wavLink=await Permit(c,clip,right,read,"sample");
                        var complete=await c.Tool("workspace_list",new{scopeId,projectId,media=true,query=image});
                        That(complete["transferChecks"]!.AsArray().Single()!["missing"]!.AsArray().Count==0&&
                            !complete.ToJsonString().Contains(clip),"Source filter disclosed or hid a grant");
                        return [r,l,wavLink];
                    }
                    object Request(string[] links,bool preview=false)=>new{scopeId,projectId,links,preview,replaceFunctions=true};
                    var links=await Grants();
                    var preview=await c.Tool(stage,Request(links,true));
                    That(preview["validated"]!.GetValue<bool>()&&preview["selected"]!.AsArray().Count==3&&
                        !preview.ToJsonString().Contains(Hash(red))&&!preview.ToJsonString().Contains(counter),"Preview disclosure");
                    var granted=(await c.Tool("workspace_list",query))["links"]!.AsArray();
                    var icon=granted.Single(x=>x!["link"].S()==links[0])!;
                    That(icon["slot"]!["transfer"]!["parameter"].S()=="picture"&&icon["slot"]!["function"]!["id"].S()==read,"Transfer metadata");
                    await peer.Tool(stage,Request(links),true);
                    await c.Tool(stage,Request(links[..2]),true);
                    await c.Tool(stage,Request([..links,links[0]]),true);
                    await c.Tool(stage,new{scopeId,projectId,links},true);
                    await c.Tool(stage,new{scopeId,projectId,links,replaceFunctions=true,binding=pair},true);
                    var withdrawn=(await c.Tool(stage,Request(links)))["task"].S();
                    await p.Click(Q("#media-clear"));await p.Wait("!"+model+".mediaBusy");
                    That((await p.Eval("request('/home/mcp/review',"+J(new{id=projectId,task=withdrawn,approve=true})+").then(()=>200,e=>e.status)")).I()==409,"Transfer survived withdrawal");
                    await c.Tool(stage,Request(links),true);
                    string freshCode=(await c.Tool("workspace_list",query))["code"].S();
                    That((await p.Eval("request('/home/mcp/media',"+J(new{id=projectId,operation="allow",code=freshCode,revision=16,resourceRevision=5,
                        source=other,hash=Hash(blue),objectId=right,field="Action",version=icon["slot"]!["version"].I(),functionId=read,parameter="icon"})+
                        ").then(()=>200,e=>e.status)")).I()==409,"Different source granted");
                    async Task<JsonNode> Offer(NativeMcpClient client,string id,string fnId,int rev){
                        var data=await client.Tool("workspace_list",new{scopeId,projectId,media=true,forCaller=id,bindingRevision=rev});
                        var text=data.ToJsonString();
                        That(!text.Contains(Hash(red))&&!text.Contains(Hash(longClip))&&!text.Contains(image)&&!text.Contains(clip)&&
                            !text.Contains("WrongOrder")&&!text.Contains("LinuxOnly")&&!text.Contains("WrongInput")&&!text.Contains(counter),"Private data or invalid ABI");
                        var offer=data["options"]!.AsArray().Single(x=>x!["function"]!["id"].S()==fnId)!;
                        That(offer["function"]!["targets"]!["linux"].S()=="common"&&offer["function"]!["packVersion"].S()=="1","No target/version");
                        return offer;
                    }
                    async Task Show(string token,int count){
                        await p.Wait("!"+model+".mcpSending&&!"+model+".mediaBusy");await p.Click(Q("#mcp-refresh"));
                        await p.Wait("!"+model+".mcpSending&&document.querySelectorAll("+J("[data-access='"+token+"'] input")+").length==="+count);
                    }
                    string Access(string token,string suffix)=>Q("[data-access='"+token+"'] "+suffix);
                    async Task Decide(string token,string op){
                        await p.Click(Access(token,"[data-grant="+op+"]"));
                        await p.Wait("!"+model+".mediaBusy&&!"+model+".mcpSending&&!"+Access(token,"[data-grant="+op+"]"));
                    }
                    async Task<JsonNode> AskAccess(NativeMcpClient client,params string[] offers)=>
                        await client.Tool(stage,new{scopeId,projectId,requestAccess=offers});
                    async Task BadDecision(string token,string[] selected){
                        That((await p.Eval("request('/home/mcp/media',"+J(new{id=projectId,operation="decideAccess",ticket=token,selected})+
                            ").then(()=>200,e=>e.status)")).I()==409,"Invalid media access decision");
                    }
                    async Task<string[]> Bundle(int rev,bool partial){
                        var goal=await c.Tool("workspace_list",new{scopeId,projectId,goal="앞으로와 확인 버튼의 자료를 유지하면서 사용 함수를 교체해줘"});
                        That(goal["revision"].I()==rev&&goal["matches"]!.AsArray().Count==2&&
                            !goal.ToJsonString().Contains(clip)&&!goal.ToJsonString().Contains(image),"Goal disclosure");
                        var found=goal["matches"]!.AsArray().ToDictionary(x=>x!["label"].S(),x=>x!["id"].S());
                        var left=await Offer(c,found["앞으로"],move,rev);
                        var rightOffer=await Offer(c,found["확인"],read,rev);
                        string leftToken=left["offer"].S(),rightToken=rightOffer["offer"].S();
                        That(left["missing"]!.AsArray().Count==1&&rightOffer["missing"]!.AsArray().Count==2,"Grant mismatch");
                        await peer.Tool(stage,new{scopeId,projectId,requestAccess=new[]{leftToken}},true);
                        await c.Tool(stage,new{scopeId,projectId,requestAccess=new[]{leftToken,leftToken}},true);
                        await c.Tool(stage,new{scopeId,projectId,requestAccess=new[]{leftToken},binding=pair},true);
                        await c.Tool("workspace_list",new{scopeId,projectId,media=true,forCaller=right,bindingRevision=rev-1},true);
                        string? previous=rev==18?null:await Permit(c,clip,button,move,"sample");
                        var request=await AskAccess(c,leftToken,rightToken);
                        string token=request["ticket"].S();
                        int count=previous==null?3:2;
                        That(request["requested"].I()==count&&request["reused"].I()==3-count&&
                            (await AskAccess(c,rightToken,leftToken))["ticket"].S()==token,"Missing-only dedup");
                        await Show(token,count);
                        string notice=(await p.Eval(Q("[data-access='"+token+"']")+".textContent")).S();
                        That(notice.Contains("확인")&&notice.Contains("same.png")&&notice.Contains("MediaPlus")&&notice.Contains("sound.wav")&&
                            notice.Contains("Board")&&notice.Contains("width → pixels")&&(previous==null||!notice.Contains("AdvanceMore")),"Wrong owner impact");
                        var key=(await p.Eval(Access(token,"input")+".value")).S();
                        await BadDecision(token,[key,key]);await BadDecision(token,[key,"unknown"]);
                        That((await c.Tool("workspace_list",query))["links"]!.AsArray().Count==3-count,"Partial grant on invalid decision");
                        if(partial)await p.Click(Access(token,"[data-pin=sample]"));
                        else for(int i=0;i<count;i++)await p.Click(Access(token,"input:not(:checked)"));
                        await Decide(token,"selected");
                        await BadDecision(token,[key]);
                        var result=await c.Tool("workspace_list",query);
                        var approved=result["links"]!.AsArray().Select(x=>x!["link"].S()).ToArray();
                        That(Frames(store).Count==rev&&approved.Length==(partial?2:3),"Unexpected write or scope");
                        if(partial){
                            That(!result.ToJsonString().Contains(image)&&!result.ToJsonString().Contains(Hash(red))&&
                                (await Offer(c,right,read,rev))["missing"]!.AsArray().Single().S()=="icon"&&
                                (await AskAccess(c,leftToken,rightToken))["status"].S()=="partial","Denied data or repeated request");
                            await c.Tool(stage,Request(approved,true),true);
                            await Decide(token,"revoke");
                            That((await c.Tool("workspace_list",query))["links"]!.AsArray().Single()!["link"].S()==previous,"Earlier link revoked");
                        }else{
                            That((await AskAccess(c,rightToken,leftToken))["status"].S()=="ready"&&
                                (await Offer(c,right,read,rev))["missing"]!.AsArray().Count==0,"Grants not reused");
                            await c.Tool(stage,Request(approved,true));
                        }
                        Console.WriteLine($"ACCESS goal, public contracts, missing only {count}, reused {3-count}, explicit {(partial?"partial then revoke":"grant")}, exact revision {rev}");
                        return approved;
                    }
                    var rejectedOffer=(await Offer(peer,right,read,16))["offer"].S();
                    var denied=(await AskAccess(peer,rejectedOffer))["ticket"].S();
                    await Show(denied,2);await Decide(denied,"reject");
                    That((await AskAccess(peer,rejectedOffer))["status"].S()=="denied"&&
                        (await peer.Tool("workspace_list",query))["links"]!.AsArray().Count==0,"Rejected request repeated");
                    await Bundle(16,true);
                    await p.Click(Q("#media-clear"));await p.Wait("!"+model+".mediaBusy");
                    await c.Tool(stage,new{scopeId,projectId,requestAccess=new[]{rejectedOffer}},true);
                    links=await Grants();
                    var staleId=(await Offer(peer,right,read,16))["offer"].S();
                    var staleTicket=(await AskAccess(peer,staleId))["ticket"].S();
                    var priorScope=Request(links,true);
                    var oldTask=(await c.Tool(stage,Request(links)))["task"].S();
                    await p.Click(Q("#mcp-revoke"));await p.Wait("!"+model+".mcpState.active");
                    await p.Click(Q("#mcp-grant"));await p.Wait(model+".mcpState.active&&!"+model+".mcpState.readOnly");
                    string newScope=(await c.Tool("confectory_status",new{}))["scope"]!["id"].S();
                    That(scopeId!=newScope,"Scope reused");
                    await c.Tool(stage,priorScope,true);
                    scopeId=newScope;query=new{scopeId,projectId,media=true};
                    await peer.Tool("confectory_status",new{});
                    That((await c.Tool("workspace_list",query))["transferChecks"]!.AsArray().Count==0&&
                        (await c.Tool("workspace_changes",new{scopeId,projectId,task=oldTask})).AsArray().Count==0,"Transferred grants or proposal");
                    await c.Tool(stage,Request(links,true),true);
                    await BadDecision(staleTicket,[]);
                    await peer.Tool(stage,new{scopeId,projectId,requestAccess=new[]{staleId}},true);
                    links=await Bundle(16,false);
                    var oldOffer=(await Offer(peer,right,read,16))["offer"].S();
                    var staleProposal=(await AskAccess(peer,oldOffer))["ticket"].S();
                    Console.WriteLine("TRANSFER missing sample pin visible without sibling data / scope revoked and renewed / old links, request and task isolated");
                    var pendingSwap=(await c.Tool(stage,Request(links)))["task"].S();
                    That((await peer.Tool("workspace_changes",new{scopeId,projectId,task=pendingSwap})).AsArray().Count==0,"Peer saw transfer");
                    async Task Draft(string expectedText,string newText,bool dirty){
                        await p.Click(Q("#mcp-panel-close"));await OpenLayout(p,button);
                        await p.Click(Find("[data-call-edit='"+button+"']"));
                        string field=Find("[data-call-literal=step]");
                        await p.Wait(field+"?.value==="+J(expectedText));await p.Fill(field,newText);
                        await p.Click(Find("#widget-call-apply"));await p.Wait(In("layoutDirty().length==="+(dirty?1:0)));
                        await p.Click(Find("#layout-close"));await p.Click(Q("#mcp-toggle"));
                    }
                    await Draft("3","24789",true);
                    await Review(pendingSwap);
                    var text=(await p.Eval(Q("#worker-group-review")+".textContent")).S();
                    That(text.Contains(move)&&text.Contains(read)&&text.Contains(clip)&&text.Contains(image)&&!text.Contains("24789"),"Incomplete transfer review");
                    await p.Click(Q("#worker-approve"));await p.Wait(Q("#worker-review-status")+".textContent.includes('미저장 초안 보존')");
                    That(Frames(store).Count==16,"Partial transfer");
                    if(rebind){
                        async Task SelectTransfer(string[] pins,int rev,int[] selected,bool undo){
                            var code=(await c.Tool("workspace_list",query))["code"].S();
                            await Grant(code,image,button,"","");
                            await Grant(code,rev==16?other:image,right,"","");
                            var all=(await c.Tool("workspace_list",query))["links"]!.AsArray();
                            string Field(string id)=>all.Single(x=>x!["slot"]!["id"].S()==id&&x["slot"]!["field"].S()=="Image")!["link"].S();
                            string leftImage=Field(button),rightImage=Field(right);
                            string[] keys=[rightImage,..pins.Reverse(),leftImage];
                            object Rebind(string[] links,bool preview,string link,string parameter="icon",string destination=read)=>new{
                                scopeId,projectId,links,preview,replaceFunctions=true,
                                bindings=new object[]{new{id=right,functionId=destination,fromFields=new[]{new{parameter,link}}},new{id=button,functionId=move}}};
                            var plan=Rebind(keys,false,leftImage);
                            await peer.Tool(stage,plan,true);
                            await c.Tool(stage,Rebind(keys,true,leftImage,"picture"),true); // old name
                            await c.Tool(stage,Rebind(keys,true,leftImage,"sample"),true);
                            await c.Tool(stage,Rebind(keys,true,leftImage,"icon",move),true);
                            await c.Tool(stage,Rebind(keys,true,pins[0]),true);
                            await c.Tool(stage,Rebind(keys[..^1],true,leftImage),true);
                            await c.Tool(stage,Rebind([..keys,leftImage],true,leftImage),true);
                            await c.Tool(stage,new{scopeId,projectId,links=keys,replaceFunctions=true,
                                bindings=new object[]{new{id=right,functionId=read,binding=pair},new{id=button,functionId=move}}},true);
                            if(rev==16)await c.Tool(stage,Rebind(keys,true,rightImage),true); // same name, different file
                            var check=await c.Tool(stage,Rebind(keys,true,leftImage));
                            var units=check["units"]!.AsArray().Select(x=>x!["unit"].I()).ToArray();
                            That(check["validated"]!.GetValue<bool>()&&!check["staged"]!.GetValue<bool>()&&
                                units.Length==4&&units[1]==units[2]&&units.Distinct().Count()==3&&
                                !check.ToJsonString().Contains(image)&&!check.ToJsonString().Contains("24789")&&Frames(store).Count==rev,"Invalid transfer preflight");
                            var task=(await c.Tool(stage,plan))["task"].S();
                            await Review(task);
                            string Box(int index)=>Q("#worker-group-review input[data-worker-index='"+index+"']");
                            await p.Wait(Box(3)+"&&"+Q("#worker-approve")+".disabled");
                            var notice=(await p.Eval(Q("#worker-group-review")+".textContent")).S();
                            That(notice.Contains("함께 교체")&&notice.Contains("icon ← picture")&&notice.Contains(read)&&notice.Contains(move)&&!notice.Contains("24789"),"Missing transfer impact");
                            foreach(int[] indexes in new[]{new[]{1},new[]{2},new[]{0,1,3},new[]{1,2,2},new[]{4}})
                                That((await p.Eval("request('/home/mcp/review',"+J(new{id=projectId,task,approve=true,selected=indexes})+").then(()=>200,e=>e.status)")).I()==409,"Incomplete transfer accepted");
                            await p.Click(Box(2));await p.Wait(Box(1)+".checked&&!"+Box(3)+".checked");
                            await p.Click(Box(1));await p.Wait("!"+Box(2)+".checked");
                            foreach(int i in selected.Where(i=>i!=2))await p.Click(Box(i));
                            await p.Click(Q("#worker-approve"));
                            await p.Wait(model+".info.revision==="+(rev+1)+"&&"+In("!workerGroup"));
                            var changes=Frames(store).Last().Commit["Changes"]!.AsArray();
                            var receipt=(await c.Tool("workspace_changes",new{scopeId,projectId,task})).AsArray().Single()!["review"]!;
                            That(receipt["confirmedRevision"].I()==rev+1&&receipt["complete"]!.GetValue<bool>()==(selected.Length==4)&&
                                receipt["appliedFields"]!.AsArray().Select(x=>(x!["id"].S(),x["field"].S())).SequenceEqual(changes.Select(x=>(x!["Target"]!["ObjectId"].S(),x["Target"]!["FieldId"].S())))&&
                                !receipt.ToJsonString().Contains(Hash(red))&&changes.Count==selected.Length,"Receipt scope");
                            That((await peer.Tool("workspace_changes",new{scopeId,projectId,task})).AsArray().Count==0,"Other client saw transfer");
                            await c.Tool(stage,plan,true);
                            foreach(var i in selected){
                                string id=i%2==0?button:right;
                                var saved=changes.Single(x=>x!["Target"]!["ObjectId"].S()==id&&x["Target"]!["FieldId"].S()==(i<2?"Action":"Image"))!["Value"]!;
                                if(i>=2){That(saved.S()==J(new{id=image,hash=Hash(red)}),"Wrong property applied");continue;}
                                var expected=i==0?baseLeft:before;
                                var value=saved.DeepClone();
                                That(value["$ref"].S()==(i==0?move:read)&&value["outputs"]![0]!["name"].S()==(i==0?"leftover":"pixels"),"Incorrect replacement");
                                value["$ref"]=expected["$ref"]!.DeepClone();value["signature"]=expected["signature"]!.DeepClone();
                                foreach(var key in new[]{"arguments","outputs"})for(int n=0;n<value[key]!.AsArray().Count;n++)
                                    value[key]![n]!["name"]=expected[key]![n]!["name"]!.DeepClone();
                                That(JsonNode.DeepEquals(value,expected),"Existing resource, scalar, guard or named target changed");
                            }
                            Console.WriteLine($"REBIND r{rev+1} selected {string.Join(",",selected)} of 0=left action, 1=right action, 2=left image, 3=right image; inseparable 1+2, single commit, exact receipt");
                            if(!undo)return;
                            await p.Wait(In("!historyBusy&&!workerGroup"));
                            await p.Click(In("$('history').hidden?$('history-toggle'):$('history-refresh')"));
                            string inverse=Find("[data-media-undo='"+(rev+1)+"']");
                            await p.Wait(inverse+"&&!"+inverse+".disabled");await p.Click(inverse);
                            await p.Wait(model+".info.revision==="+(rev+2)+"&&"+In("!workerGroup"));
                            var restored=Frames(store).Last().Commit["Changes"]!.AsArray();
                            That(restored.Count==changes.Count&&restored.All(x=>changes.Any(y=>JsonNode.DeepEquals(y!["Target"],x!["Target"]))&&
                                (x!["Target"]!["FieldId"].S()=="Image"?x["Value"].S()=="":JsonNode.DeepEquals(x["Value"],x["Target"]!["ObjectId"].S()==button?baseLeft:before))),"Incomplete inverse");
                            await p.Click(In(Q("#history-toggle")));
                            Console.WriteLine($"REBIND r{rev+2} restored exactly {restored.Count} entries");
                        }
                        await SelectTransfer(links,16,[1,2],true);
                        await Draft("24789","3",false);
                        await BadDecision(staleProposal,[]);
                        await SelectTransfer(await Bundle(18,false),18,[3],true);
                        await SelectTransfer(await Bundle(20,false),20,[0,1,2,3],true);
                        await SelectTransfer(await Bundle(22,false),22,[0,1,2],false);
                    }else{
                        await Draft("24789","3",false);
                        async Task CommitSwap(string[] edges,int r){
                            string task=(await c.Tool(stage,Request(edges)))["task"].S();
                            await Accept(task,r);
                            await p.Wait("!"+model+".mcpSending");await p.Click(Q("#mcp-refresh"));
                            await p.Wait("!"+model+".mcpSending&&"+Q("#media-requests")+".hidden");
                            var receipt=(await c.Tool("workspace_changes",new{scopeId,projectId,task})).AsArray().Single()!;
                            That(receipt["review"]!["confirmedRevision"].I()==r&&!receipt.ToJsonString().Contains(clip)&&
                                !receipt.ToJsonString().Contains(Hash(red)),"Owner refresh lost status or exposed expired resource");
                            That((await c.Tool("workspace_list",query))["links"]!.AsArray().Count==0,"Expired links still available");
                            Console.WriteLine($"ACCESS confirmed r{r} after owner refresh, status only, expired links absent");
                            var changes=Frames(store).Last().Commit["Changes"]!.AsArray();
                            That(changes.Count==2&&changes.All(c=>c!["Target"]!["FieldId"].S()=="Action"),"Partial batch");
                            var after=changes.Select(c=>c!["Value"]!).ToArray();
                            foreach(var (old,name) in new[]{(baseLeft,move),(before,read)}){
                                var value=after.Single(v=>v["$ref"].S()==name).DeepClone();
                                That(value["outputs"]![0]!["name"].S()==(name==move?"leftover":"pixels"),"Output mapping");
                                value["$ref"]=old["$ref"]!.DeepClone();value["signature"]=old["signature"]!.DeepClone();
                                foreach(var keyName in new[]{"arguments","outputs"})for(int i=0;i<value[keyName]!.AsArray().Count;i++)
                                    value[keyName]![i]!["name"]=old[keyName]![i]!["name"]!.DeepClone();
                                That(JsonNode.DeepEquals(value,old),"Sibling changed");
                            }
                            await c.Tool(stage,Request(edges),true);
                        }
                        await CommitSwap(links,17);
                        await p.Wait(In("!historyBusy"));await p.Click(In("$('history').hidden?$('history-toggle'):$('history-refresh')"));
                        await p.Wait(Find("[data-call-undo='17']"));await p.Click(Find("[data-call-undo='17']"));
                        await p.Wait(model+".info.revision===18");
                        var restored=Frames(store).Last().Commit["Changes"]!.AsArray();
                        That(restored.Count==2&&restored.Any(v=>JsonNode.DeepEquals(v!["Value"],baseLeft))&&restored.Any(v=>JsonNode.DeepEquals(v!["Value"],before)),"Incomplete inverse");
                        await BadDecision(staleProposal,[]);
                        await peer.Tool(stage,new{scopeId,projectId,requestAccess=new[]{oldOffer}},true);
                        await CommitSwap(await Bundle(18,false),19);
                        Console.WriteLine("TRANSFER exact clip+image grants / target, ABI, wrong kind, duplicate, missing, wrong source, peer, withdrawal and local draft blocked / r17 Undo r18 regrant r19");
                    }
                }
                if(pinEdit){
                    const string otherState=ns+"Widget__State___Cursor";
                    var baseAction=Latest().DeepClone();
                    var found=await c.Tool("workspace_list",new{scopeId,projectId,goal="앞으로 버튼의 이동량과 남은 값 연결을 바꿔줘"});
                    var match=found["matches"]!.AsArray().Single()!;
                    That(match["managed"]!.GetValue<bool>()&&match["id"].S()==button&&!found.ToJsonString().Contains(clip)&&
                        !found.ToJsonString().Contains("step"),"Managed goal leaked call or missed visible button");
                    await c.Tool("workspace_inspect",new{scopeId,projectId,id=button,bindingRevision=16},true);
                    async Task<string> Allow(string name){
                        var code=(await c.Tool("workspace_list",query))["code"].S();
                        if(!(await p.Eval(Q("#media-panel")+".open"))!.GetValue<bool>())await p.Click(Q("#media-panel summary"));
                        await p.Fill(Q("#media-code"),code);await p.Click(Q("#media-load"));await p.Wait("!"+model+".mediaBusy");
                        var select=Q("#media-pin");
                        string index=(await p.Eval("[..."+select+".options].find(x=>x.text.startsWith('앞으로 · ')&&x.text.includes("+J(" "+name+" (int)")+")&&x.text.includes("+J(button)+"))?.value??'missing'")).S();
                        That(index!="missing","Missing selected input "+name+" "+await p.Eval(select+".textContent"));
                        await p.Fill(select,index);await p.Click(Q("#media-permit-pin"));await p.Wait("!"+model+".mediaBusy");
                        That((await p.Eval(Q("#media-status")+".textContent")).S().Contains("변경 제안 허용"),"Pin grant refused");
                        var list=await c.Tool("workspace_list",new{scopeId,projectId,media=true,query=button});
                        var item=list["links"]!.AsArray().Single(x=>x!["slot"]!["function"]!["parameter"].S()==name)!;
                        var pin=item["slot"]!["pin"]!;
                        That(pin["current"]!["name"].S()==name&&item["source"]==null&&!list.ToJsonString().Contains(clip)&&
                            !list.ToJsonString().Contains(Hash(longClip))&&!list.ToJsonString().Contains(active),"Unapproved data");
                        if(name=="step")That(pin["current"]!["literal"].I()==3&&!list.ToJsonString().Contains(counter),"Other input disclosed");
                        return item["link"].S();
                    }
                    object Edit(int step)=>new{arguments=new[]{new{name="step",literal=step}}};
                    Task<JsonNode> Submit(string[] links,object binding,bool preview=false,bool fail=false)=>
                        c.Tool(stage,new{scopeId,projectId,links,binding,preview},fail);
                    var expired=await Allow("step");
                    var revokedTask=(await Submit([expired],Edit(4)))["task"].S();
                    await p.Click(Q("#media-clear"));await p.Wait("!"+model+".mediaBusy");
                    await Submit([expired],Edit(4),fail:true);
                    That((await p.Eval("request('/home/mcp/review',"+J(new{id=projectId,task=revokedTask,approve=true})+").then(()=>200,e=>e.status)")).I()==409,"Revoked change approved");
                    var oldStep=await Allow("step");
                    var staleTask=(await Submit([oldStep],Edit(4)))["task"].S();
                    var create=await c.Tool("workspace_stage_state",new{scopeId,projectId,revision=16,root=(await Widget())["createState"]!["root"].S(),
                        id="Cursor",label="Counter",type="int",initial=3});
                    await Accept(create["task"].S(),17);
                    That(!(await c.Tool("workspace_changes",new{scopeId,projectId,task=staleTask}))[0]!["review"]!["current"]!.GetValue<bool>(),"Changed revision accepted");
                    await Submit([oldStep],Edit(4),fail:true);
                    var stepLink=await Allow("step");
                    await peer.Tool(stage,new{scopeId,projectId,links=new[]{stepLink},binding=Edit(4)},true);
                    await Submit([stepLink],Edit(3),fail:true);
                    await Submit([stepLink],new{arguments=new[]{new{name="step",literal=false}}},fail:true);
                    await Submit([stepLink],new{arguments=new[]{new{name="clip",source=otherState}}},fail:true);
                    await Submit([stepLink],new{arguments=new[]{new{name="step",literal=4}},enabledWhen=active},fail:true);
                    await Submit([stepLink],new{arguments=new[]{new{name="step",literal=4}},outputs=new[]{new{name="remaining",state=otherState}}},fail:true);
                    await Submit([stepLink],new{arguments=new[]{new{name="step",source=active}}},fail:true);
                    var seen=(await c.Tool("workspace_changes",new{scopeId,projectId})).AsArray().Count;
                    var preview=await Submit([stepLink],Edit(4),true);
                    That(!preview["staged"]!.GetValue<bool>()&&preview["validated"]!.GetValue<bool>()&&
                        (await c.Tool("workspace_changes",new{scopeId,projectId})).AsArray().Count==seen&&Frames(store).Count==17,"Preview side effects");
                    Console.WriteLine("PINS goal by label, one pin only, revoked and stale denied, no sibling data, peer and wrong type denied, preview no write");
                    object PatchRows(string state)=>new{arguments=new object[]{new{name="step",literal=4},new{name="position",source=otherState}},
                        outputs=new[]{new{name="remaining",state}}};
                    async Task Apply(string stepId,int r){
                        var output=await Allow("remaining");var input=await Allow("position");
                        var options=await c.Tool("workspace_list",new{scopeId,projectId,media=true,forLink=output,query="Counter"});
                        var ids=options["states"]!.AsArray().Select(x=>x!["id"].S()).ToHashSet();
                        That(ids.SetEquals([counter,otherState])&&!options.ToJsonString().Contains("initial")&&
                            !options.ToJsonString().Contains(clip),"Wrong typed candidates");
                        await peer.Tool("workspace_list",new{scopeId,projectId,media=true,forLink=output},true);
                        var second=await c.Tool("workspace_list",new{scopeId,projectId,media=true,forLink=input,query="Counter",after=counter});
                        That(second["states"]!.AsArray().Single()!["id"].S()==otherState,"State cursor");
                        Console.WriteLine("PINS exact output and input state search, same label / different IDs, peer denied, no initial values");
                        string[] links=[output,stepId,input];
                        await Submit(links,PatchRows(ns+"Widget__Board"),fail:true);
                        await Submit(links,PatchRows(active),fail:true);
                        await Submit(links,Edit(4),fail:true);
                        await Submit([stepId,stepId],Edit(4),fail:true);
                        await Submit(links,PatchRows(otherState),true);
                        var task=(await Submit(links,PatchRows(otherState)))["task"].S();
                        await Accept(task,r);
                        var expectedCall=baseAction.DeepClone();
                        expectedCall["arguments"]![1]!["source"]=otherState;
                        expectedCall["arguments"]![2]!["literal"]=4;
                        expectedCall["outputs"]![0]!["state"]=otherState;
                        That(JsonNode.DeepEquals(Latest(),expectedCall),"Other pins or condition edited");
                        var result=(await c.Tool("workspace_changes",new{scopeId,projectId,task}))[0]!["review"]!;
                        That(result["confirmedRevision"].I()==r&&!result.ToJsonString().Contains(clip),"Pin receipt leaked");
                    }
                    await Apply(stepLink,18);
                    await p.Wait(In("!historyBusy"));await p.Click(In("$('history').hidden?$('history-toggle'):$('history-refresh')"));
                    await p.Wait(Find("[data-call-undo='18']"));await p.Click(Find("[data-call-undo='18']"));
                    await p.Wait(model+".info.revision===19");
                    That(JsonNode.DeepEquals(Latest(),baseAction),"Pin group Undo");
                    await Apply(await Allow("step"),20);
                    Console.WriteLine("PINS input source + literal + named destination r18, Undo all r19, fresh r20. Same-label independent Counter and Cursor, resource and guard retained");
                }
            }
            Console.WriteLine(impact?"IMPACT r10 managed, Undo r11, rebind r12":optional?"PACK binding r5 / Undo r6 / raw route rejected / fresh r7":"REFERENCE approval r2 / Undo r3 / raw route rejected / fresh r4");
            }
        }
        await using(var host=await StartHome(config,environment:env))
        await using(var c=Client())
        await using(var p=await Owner(host)){
            await Pair(c);
            That((await c.Tool("confectory_status",new{}))["scope"]==null,"Restored grant after restart");
            await OpenLayout(p);
            if(rebind)await p.Wait(In(Q("[data-layout-properties='"+button+"'] [data-layout-field='Image']")+"?.value.includes("+J(image)+")"));
            if(jointMedia)await p.Wait(In(Q("[data-layout-properties='"+button+"'] [data-layout-field='Image']")+"?.value.includes("+J(other)+")"));
            if(swap){
                await p.Click(In(Q("[data-call-edit='"+button+"']")));
                await p.Wait(In(split?Q("[data-call-literal=step]")+"?.value==='4'":Q("[data-call-literal=factor]")+"?.value==='2'"));
                await p.Click(In(Q("#widget-call-cancel")));
            }else await p.Wait(In(Q("[data-call-binding='"+button+"']")+"?.textContent.includes("+J(mixed?clip:image)+")"));
            await p.Click(In(Q("#layout-close")));
            Console.WriteLine(split?"SPLIT reopened left step 4":swap?"SWAP reopened exact left factor 2":"REFERENCE reopened Widget shows the confirmed reference ID");
            if(optional){
                await p.Click(Q("#mcp-toggle"));await p.Wait(model+".mcpState!=null");await p.Click(Q("#mcp-grant"));
                await p.Wait(model+".mcpState.active");
                var scopeId=(await c.Tool("confectory_status",new{}))["scope"]!["id"].S();
                if(impact){
                    var usage=await c.Tool("workspace_list",new{scopeId,projectId,packs=true,pack=offset,usage=true});
                    That(usage["direct"]!.GetValue<bool>()==split&&usage["uses"]!.AsArray().Any(x=>x!["reason"].S()=="superseded"),"History lost on restart");
                    await c.Tool("workspace_inspect",new{scopeId,projectId,id=ns+"Widget__Board__Right",bindingRevision=split?7:swap?9:12,alternatives=true,replacement=offset+"::Apply"},true);
                }
                var found=await c.Tool("workspace_list",new{scopeId,projectId,packs=true,pack=swap?scale:pack});
                That(found["direct"]!.GetValue<bool>()&&found["proof"]==null,"Replayed pack missing");
                await p.Click(Q("#mcp-revoke"));await p.Wait("!"+model+".mcpState.active");await p.Click(Q("#mcp-panel-close"));
                Console.WriteLine("PACK new read grant after restart sees persisted use, not old permissions");
            }
            await CheckTextPlay(p,host,rebind?23:transfer?19:split?7:swap?9:pinEdit?20:jointMedia?21:initialGroup?18:mixed?16:impact?12:optional?7:4,swap?scale+"::Apply":transfer?pack+"::AdvanceMore":mixed?"Confectory.ResourceInspection::Advance":fn,_=>{},async game=>{
                await game.Wait("!window.opener&&runOutput?.surfaceCursor&&job.frame.inputEnabled&&document.activeElement===canvas",45);
                async Task Gauge(int n,int value)=>await game.Wait("job.frame.inputAck==="+n+"&&(()=>{const data=canvas.getContext('2d').getImageData(0,0,480,1).data;let w=0;while(w<480&&data[w*4]===32&&data[w*4+1]===208)w++;return w==="+value*8+"})()",20);
                await Gauge(0,swap?3:17);
                if(swap){
                    await game.KeyPress("Enter","Enter",13);await Gauge(1,split?7:6);
                    await game.KeyPress(" ","Space",32);await Gauge(2,split?21:18);return;
                }
                if(mixed){
                    await game.KeyPress(" ","Space",32);await Gauge(1,transfer?12:11);
                    await game.KeyPress("Enter","Enter",13);await Gauge(2,transfer?6:pinEdit?7:5);
                    await game.KeyPress("Enter","Enter",13);await Gauge(3,pinEdit?8:9);
                    return;
                }
                await game.KeyPress("Enter","Enter",13);await Gauge(1,2);
                await game.KeyPress(" ","Space",32);await Gauge(2,impact?6:1);
            });
            Console.WriteLine(transfer?"TRANSFER Linux Play 17 → 12 → 6 → 9":split?"SPLIT Linux Play 3 → 7 → 21":swap?"SWAP Linux Play 3 → 6 → 18":impact?"IMPACT fresh Linux Play 17 → 2 → 6":pinEdit?"PINS fresh Linux Play 17 → 11 → 7 → 8":mixed?"MIXED fresh Linux Play 17 → 11 (width 2) → 5 (remaining 6) → 9":"REFERENCE fresh Linux Play 17 → PNG width 2 → 1");
            string build=(await p.Eval(model+".jobs.find(j=>!j.playerWindow&&j.state==='completed'&&j.kind!=='run')?.id??"+model+".jobs.at(-1).id")).S();
            var receipt=Parse(File.ReadAllText(Path.Combine(await host.Artifact(build),"reconstruction-receipt.json")));
            if(optional){
                string built=File.ReadAllText(Path.Combine(await host.Artifact(build),"project.cproj"));
                That((swap?!built.Contains("dependency "+pack+" "):built.Contains("dependency "+pack+" version \"1\";"))&&!built.Contains("dependency Confectory.FileStream ")&&!built.Contains("dependency Confectory.ProjectResources ")&&
                    built.Contains("entry Blank.Panel::Start;"),"Unexpected emitted dependencies or entry");
                if(group)That(built.Contains("dependency "+scale+" version \"2\";")&&built.Contains("dependency "+offset+" ")==split&&
                    !built.Contains("dependency Confectory.IntegerRange "),"Wrong materialized roots");
                Console.WriteLine("PACK detached manifest: only approved roots, entry and original source unchanged");
                Same(source,original);
            }
            string output=receipt["report"]!["output"].S();

            if(jointMedia)That(File.ReadAllBytes(Path.Combine(output,"assets",other)).SequenceEqual(blue),"Missing separate button PNG");
            if(!swap)That(Directory.GetFiles(Path.Combine(output,"assets")).Length==(jointMedia?3:mixed?2:1)&&(!mixed||File.ReadAllBytes(Path.Combine(output,"assets",clip)).SequenceEqual(longClip))&&File.ReadAllBytes(Path.Combine(output,"assets",image)).SequenceEqual(red),"Wrong export");
            foreach(string file in Directory.GetFiles(output,"*",SearchOption.AllDirectories)){
                string copy=Path.Combine(detached,Path.GetRelativePath(output,file));
                Directory.CreateDirectory(Path.GetDirectoryName(copy)!);HostTools.WriteFixture(copy,File.ReadAllBytes(file));
            }
        }
        var standalone=detached;
        var info=new System.Diagnostics.ProcessStartInfo(tools.Dotnet){WorkingDirectory=standalone,UseShellExecute=false,
            RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true};
        info.ArgumentList.Add("Confectory.App.dll");
        info.Environment.Clear();info.Environment["DOTNET_ROOT"]=Path.GetDirectoryName(tools.Dotnet);
        info.Environment["TMPDIR"]=tools.BuildTemp;
        using var playerOnly=System.Diagnostics.Process.Start(info)!;

        foreach(var key in mixed?new[]{"Space","Enter","Enter"}:new[]{"Enter","Space"})await playerOnly.StandardInput.WriteLineAsync(key);
        playerOnly.StandardInput.Close();
        await playerOnly.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(20));
        string stdout=await playerOnly.StandardOutput.ReadToEndAsync();

        var expected=transfer?new[]{17,12,6,9}:split?new[]{3,7,21}:swap?new[]{3,6,18}:pinEdit?new[]{17,11,7,8}:mixed?new[]{17,11,5,9}:new[]{17,2,impact?6:1};
        var values=stdout.Split('\n').Select(x=>x.Trim()).Where(x=>x.StartsWith("Board  /  Points = "));
        That(playerOnly.ExitCode==0&&values.SequenceEqual(expected.Select((n,i)=>"Board  /  Points = "+n+
            (pinEdit?" / Counter [Counter] = "+new[]{0,2,2,2}[i]+" / Enabled [Enabled] = True / Counter [Cursor] = "+new[]{3,3,4,3}[i]:mixed?" / Counter [Counter] = "+(transfer?new[]{0,2,5,2}:new[]{0,2,6,2})[i]+" / Enabled [Enabled] = True":""))),"Detached "+stdout);
        Console.WriteLine((mixed?"MIXED":"REFERENCE")+" host stopped "+string.Join(" → ",values));
        if(swap){Same(source,original);pass(split?"SPLIT detached 3 → 7 → 21 after Home and MCP shutdown":"SWAP detached 3 → 6 → 18 after Home and MCP shutdown");return;}
        // Only mutate the disposable detached copy. The original project,
        // immutable build and journal stay intact.
        async Task Refused(string resource,byte[] changed,string expected)
        {
            File.WriteAllBytes(Path.Combine(standalone,"assets",resource),changed);
            using var invalid=System.Diagnostics.Process.Start(info)!;
            await invalid.StandardInput.WriteLineAsync(mixed?"Space":"Enter");invalid.StandardInput.Close();
            await invalid.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(20));
            var error=await invalid.StandardError.ReadToEndAsync();
            That(invalid.ExitCode!=0&&error.Contains(expected),"Unexpected stale reference result "+error);
        }
        await Refused(image,red[..^1],"runtime_resource_size");
        var corrupted=red.ToArray();corrupted[^1]^=1;
        await Refused(image,corrupted,"runtime_resource_hash");
        if(mixed){
            File.WriteAllBytes(Path.Combine(standalone,"assets",image),red);
            var altered=longClip.ToArray();altered[^1]^=1;
            await Refused(clip,altered,"runtime_resource_hash");
            Console.WriteLine("MIXED changed WAV rejected before consumption");
        }
        Console.WriteLine("REFERENCE detached truncation and one-byte modification rejected by size and hash");
        Same(source,original);
        pass("REFERENCE confirmed asset only / detached game after Home and MCP shutdown");
    }
}
