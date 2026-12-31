using System.Security.Cryptography;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task LiveReusablePack()
    {
        const string ns="Reuse.Live",native="Confectory.RenderAuthoring",runtime="Confectory.RuntimeBase",
            compute=ns+"::Compute",graph=ns+"::ComputeBody",counter=ns+"::Counter",reader=ns+"::ReadCount",support="Reuse.Support";
        string root=Path.Combine(tools.Root,"live-reusable"),producer=root+"-producer",producerStore=producer+"-store",package=root+"-export";
        Directory.CreateDirectory(root);byte[] png=PicturePng(255,0,0);
        string assetId=Guid.NewGuid().ToString("N"),hash=Convert.ToHexString(SHA256.HashData(png)).ToLowerInvariant();
        string image=Path.Combine(root,"asset.png"),unrelated=Path.Combine(root,"other.png");HostTools.WriteFixture(image,png);HostTools.WriteFixture(unrelated,PicturePng(0,0,255));
        void Native(string source)
        {
            foreach(var (folder,pack) in new[]{("runtime-base",runtime),("render-authoring",native)})
            {
                string destination=Path.Combine(source,folder);Directory.CreateDirectory(destination);
                foreach(string file in Directory.GetFiles(Path.Combine(tools.Repo,"packs",folder)).Where(file=>Path.GetExtension(file) is ".celem" or ".csbody" or ".cpack"))
                    HostTools.WriteFixture(Path.Combine(destination,Path.GetFileName(file)),File.ReadAllBytes(file));
                Append(source,"project.cproj",$"registry {pack} \"{folder}/pack.cpack\"; dependency {pack} version \"0.1.0\";");
            }
        }
        await tools.Emit(producer);Native(producer);
        await tools.Emit(Path.Combine(producer,"reuse"),"--emit-overlay-reusable-live-fixture");
        Write(producer,"reuse/pack.cpack",$$"""
            pack {{ns}} version "1" {
                dependency {{native}} version "0.1.0"; dependency {{runtime}} version "0.1.0"; dependency {{support}} version "1";
                element Mood enum "mood.celem"; element Info schema "info.celem";
                element CounterSchema schema "schema.celem"; element Counter object "counter.celem";
                element Render object "render.celem"; element Rules module "rules.celem";
                element Slot function "slot.celem"; element SlotBody implementation "slot-body.celem";
                element Compute function "compute.celem"; element ComputeBody implementation "compute-body.celem";
                element ReadCount function "read.celem"; element ReadCountBody implementation "read-body.celem";
            }
            """);
        Write(producer,"reuse/mood.celem",$"enum {ns}::Mood {{ value editorEnumProfile=\"nominal-members-native-v2\"; value editorEnumValues={J(J(new[]{new{id="ready",name="Ready"}}))}; value editorEnumNumbers={J(J(new Dictionary<string,int>{{"ready",12}}))}; }}");
        Write(producer,"reuse/info.celem",$"schema {ns}::Info {{ field Detail single general int; }}");
        Write(producer,"reuse/schema.celem",$"schema {ns}::CounterSchema {{ field Count single general long; field Label single general string; field Mode single enum {ns}::Mood; field Part single compound {ns}::Info; }}");
        Write(producer,"reuse/counter.celem",$"object {counter} {{ use schema {ns}::CounterSchema; module {ns}::Rules; data Count=41; data Label=\"example\"; data Mode=\"ready\"; data Part={{ Detail=9; }}; }}");
        Write(producer,"reuse/rules.celem",$"module {ns}::Rules {{ require {ns}::Slot (int) -> int; default {ns}::Slot with {ns}::SlotBody; }}");
        Write(producer,"reuse/slot.celem",$"function {ns}::Slot (int n) -> int {{ }}");
        Write(producer,"reuse/slot-body.celem",$"implementation {ns}::SlotBody for {ns}::Slot (int n) -> int {{ body common \"slot.csbody\"; }}");
        Write(producer,"reuse/slot.csbody","return n+1;");
        Write(producer,"reuse/read.celem",$"function {reader} () -> int {{ use object {counter}; provide {reader} with {ns}::ReadCountBody; }}");
        Write(producer,"reuse/read-body.celem",$"implementation {ns}::ReadCountBody for {reader} () -> int {{ import {support}::Bonus as Bonus () -> int; body common \"read.csbody\"; }}");
        // RuntimeBase.ReadDeclaredLong intentionally accepts only ProjectPack
        // objects. Preserve that boundary; inspect the actual linked public
        // typed declaration instead, as the native Rig examples do.
        Write(producer,"reuse/read.csbody",$$"""
            using var catalog=System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllBytes(System.IO.Path.Combine(AppContext.BaseDirectory,"public-linkage.json")));
            var row=System.Linq.Enumerable.Single(catalog.RootElement.GetProperty("elements").EnumerateArray(),e=>e.GetProperty("id").GetString()=={{J(counter)}});
            var typed=row.GetProperty("typedData");var contracts=row.GetProperty("typedDataContracts");
            if(contracts.GetProperty("Mode").GetProperty("type").GetString()!={{J(ns+"::Mood")}}||contracts.GetProperty("Part").GetProperty("type").GetString()!={{J(ns+"::Info")}}||
               typed.GetProperty("Part").GetProperty("members").GetProperty("Detail").GetProperty("scalar").GetInt32()!=9)throw new InvalidOperationException("Imported nominal contract differs");
            int value=typed.GetProperty("Count").GetProperty("scalar").GetInt32();
            Console.WriteLine("reusable declared count="+value);Console.WriteLine("reusable dependency="+calls.Bonus.Invoke());return value;
            """);
        Directory.CreateDirectory(Path.Combine(producer,"support"));
        Write(producer,"support/pack.cpack",$"pack {support} version \"1\" {{ element Bonus function \"bonus.celem\"; element BonusBody implementation \"body.celem\"; }}");
        Write(producer,"support/bonus.celem",$"function {support}::Bonus () -> int {{ provide {support}::Bonus with {support}::BonusBody; }}");
        Write(producer,"support/body.celem",$"implementation {support}::BonusBody for {support}::Bonus () -> int {{ body common \"bonus.csbody\"; }}");
        Write(producer,"support/bonus.csbody","return 3;");
        string doc=J(new{schemaVersion=1,categories=new[]{new{id="Pictures",baseActions=new[]{new{id="Flip",meaning="Finished images"}}}},@object=new{id="Art",category="Pictures",expression="Completed artwork",picture=new{id=assetId,hash}}});
        Write(producer,"reuse/render.celem",$"object {ns}::Render extends {native}::RenderDefinitionDocument {{ value document = {J(doc)}; }}");
        Append(producer,"project.cproj",$"registry {ns} \"reuse/pack.cpack\"; dependency {ns} version \"1\"; registry {support} \"support/pack.cpack\";");
        var producerBytes=Snapshot(producer);var(producerApproval,_)=await tools.Inspect(producer,producerStore,["--integrated","--managed-packs="+ns,"--managed-authoring"]);
        string Config(string source,string store,string approval,bool producer,string? digest=null)
        {
            string path=store+"-home.json";
            // Only the host chooses the disconnected package path/digest.
            var row=new JsonObject{["id"]="project",["label"]="Live reusable registration",["root"]=source,["store"]=store,
                ["projectFile"]=Path.Combine(source,"project.cproj"),["approval"]=approval};
            if(producer){row["managedPacks"]=ns;row["managedAuthoring"]=true;}
            if(digest is not null)row["reusablePacks"]=new JsonArray(new JsonObject{["id"]="bundle",["root"]=package,["digest"]=digest});
            HostTools.WriteFixtureText(path,new JsonObject{["projects"]=new JsonArray(row)}.ToJsonString());return path;
        }
        const string model="editors.get('project')";
        string E(string id)=>"document.querySelector("+J("#"+id)+")";
        string Inside(string expression)=>"document.querySelector('iframe[data-project=project]').contentWindow.eval("+J(expression)+")";
        async Task<Page> Open(HomeHost host)
        {
            var p=await browser.NewPage(host.Url);await p.Fill(E("home-token"),host.Token);await p.Click(E("home-connect"));await p.Wait("!"+E("catalog")+".hidden");
            await p.Click("document.querySelector('#project-list [data-open-project=project]')");await p.Wait(model+"?.ready===true");return p;
        }
        async Task OpenDoc(Page p,string id)
        {
            await p.Eval(Inside("openObject("+J(id)+")"));await p.Wait(Inside("windows.has("+J(id)+")"));
        }
        async Task Save(Page p,string id,string field,string value,object expected)
        {
            string state=Page.State(id,field);
            await p.Fill(Inside(state+".input"),value);await p.Click(Inside(state+".save"));
            await p.Wait(Inside(state+"?.saved&&JSON.stringify("+state+".saved.value)===JSON.stringify("+J(expected)+")&&!"+state+".pending&&!"+state+".dirty"));
        }
        await using(var host=await StartHome(Config(producer,producerStore,producerApproval,true)))
        await using(var p=await Open(host))
        {
            await p.Click(E("resource-toggle"));await p.Wait(model+".resources?.revision===0");
            await p.ChooseFile("#resource-file",image);await p.Wait(model+".resourceDraft!==null");
            await p.Eval(model+".resourceDraft.id="+J(assetId));await p.Click(E("resource-import"));await p.Wait(model+".resources.revision===1&&"+model+".resourceDraft===null");
        }
        var producerBefore=Snapshot(producerStore);
        var exported=await tools.Probe("--export-reusable-native-pack-resources",producerStore,"0","1",producerApproval,"-",ns,package);
        string digest=exported["digest"].S();var packageBefore=Snapshot(package);
        string source=root+"-consumer",store=source+"-store";
        await tools.Emit(source);Native(source);
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        string config=Config(source,store,approval,false,digest);
        string anchor=Id("Anchorone"),other=Id("Other"),caller=Id("FirstBody"),slot="insert:after:exit:return",unrelatedId="";
        async Task Job(HomeHost host,Page p)
        {
            await p.Fill(E("run-target"),"portable");await p.Click(E("run"));await p.Wait(model+".jobs.some(j=>j.state==='awaiting-approval')",120);
            string job=(await p.Eval(model+".jobs.find(j=>j.state==='awaiting-approval').id")).S();
            var review=await host.Review(job);
            That(review["resourceDigest"].S().Length==64,"Native live registration resource snapshot absent");
            await host.Command("approve "+job+" "+review["approval"].S());
            string status=model+".jobs.find(j=>j.id==="+J(job)+")";
            await p.Wait("['completed','failed','cancelled'].includes("+status+".state)",180);
            That((await p.Eval(status+".state")).S()=="completed","Native live registration Build/Run failed: "+(await p.Eval(status+".message")).S()+"; "+host.FailureReason(job));
            await p.Wait("jobLogs.get("+J(job)+")?.includes('reusable graph run')&&jobLogs.get("+J(job)+")?.includes('reusable declared count=41')&&jobLogs.get("+J(job)+")?.includes('reusable dependency=3')",20);
            string artifact=await host.Artifact(job);
            var result=Parse(File.ReadAllText(Path.Combine(artifact,"reconstruction-receipt.json")));
            string output=result["report"]!["output"].S();
            That(File.ReadAllBytes(Path.Combine(output,"assets",assetId)).AsSpan().SequenceEqual(png)&&!File.Exists(Path.Combine(output,"assets",unrelatedId)),"Actual executable asset snapshot includes unrelated resource or differs");
        }
        await using(var host=await StartHome(config))
        await using(var p=await Open(host))
        {
            await OpenDoc(p,anchor);await Save(p,anchor,"Count","7",7);
            await p.Click(E("resource-toggle"));await p.Wait(model+".resources?.revision===0");
            await p.ChooseFile("#resource-file",unrelated);await p.Wait(model+".resourceDraft!==null");
            unrelatedId=(await p.Eval(model+".resourceDraft.id")).S();
            await p.Click(E("resource-import"));await p.Wait(model+".resources.revision===1&&"+model+".resourceDraft===null");
            byte[] localResources=ReadObservedBytes(Path.Combine(store,"resources.journal"));
            await p.Click(E("resource-close"));
            await OpenDoc(p,caller);await OpenDoc(p,other);
            await p.Fill(Inside(Page.State(other,"Name")+".input"),"local draft remains");
            var before=await host.PackReply("inspect-reusable-pack project bundle 1","INSPECT");
            That(before["parts"]!.AsArray().Select(row=>row!["namespace"].S()).ToHashSet().SetEquals([ns,support])&&before["ids"]!.AsArray().Any(row=>row.S()==compute)&&before["assets"]!.AsArray().Single()!["id"].S()==assetId,"Inspection didn't include exact declarations/assets");
            await Save(p,anchor,"Count","8",8);
            await host.PackReply("approve-reusable-pack project bundle 1 "+before["approval"].S(),"REFUSED");
            var reviewed=await host.PackReply("inspect-reusable-pack project bundle 2","INSPECT");
            string asset=Path.Combine(package,"resources",assetId+".png");
            HostTools.WriteFixture(asset,PicturePng(0,255,0));
            await host.PackReply("approve-reusable-pack project bundle 2 "+reviewed["approval"].S(),"REFUSED");
            HostTools.WriteFixture(asset,png);
            That(Frames(store).Count==2,"Refusal modified project revision");
            reviewed=await host.PackReply("inspect-reusable-pack project bundle 2","INSPECT");
            var committed=await host.PackReply("approve-reusable-pack project bundle 2 "+reviewed["approval"].S(),"COMMITTED");
            That(committed["revision"].I()==3&&!committed["compiled"]!.GetValue<bool>()&&!committed["executed"]!.GetValue<bool>(),"Registration not one ordinary confirmed frame");
            await p.Wait(Inside("catalogEntries.has("+J(graph)+")&&catalogEntries.has("+J(ns+"::Mood")+")&&catalogEntries.has("+J(ns+"::Rules")+")&&catalogEntries.has("+J(counter)+")"));
            await p.Wait(Inside(Page.State(other,"Name")+".dirty&&"+Page.State(other,"Name")+".input.value==='local draft remains'"));
            await p.Wait(Inside(Page.State(anchor,"Count")+".saved.value===8"));
            await OpenDoc(p,graph);await p.Wait(Inside(Page.State(graph,"$graph")+"?.saved.graph.nodes[0].id==='result'&&"+Page.State(graph,"$graph")+".input.disabled"));
            await OpenDoc(p,counter);await p.Wait(Inside(Page.State(counter,"$definition")+"?.saved.value.includes('41')"));
            await p.Click(E("resource-toggle"));await p.Wait(model+".resources?.items.some(item=>item.id==="+J(assetId)+"&&item.imported===true)");
            That((await p.Eval(model+".resources.revision")).I()==1&&ReadObservedBytes(Path.Combine(store,"resources.journal")).AsSpan().SequenceEqual(localResources),"Registration changed the existing resource ledger");
            string remove=J(new{id="project",revision=1,command=Guid.NewGuid().ToString("N"),operation="remove",resource=assetId});
            That((await p.Eval("(async()=> (await fetch('/home/resources/layout',{method:'POST',headers:{Authorization:'Bearer '+homeToken,'Content-Type':'application/json'},body:"+J(remove)+"})).status)()")).I()==409,"Imported immutable resource deletion accepted");
            await p.Click(E("resource-close"));
            // Existing root graph stays open across registration; its read-only
            // call catalog must be refreshed through normal semantic notices.
            async Task Insert(string field,string function)
            {
                string form=Page.Field(caller,field);
                await p.Fill(Inside(form+".querySelector('[data-part=insert-kind]')"),"call");
                await p.Wait(Inside(form+".querySelector('[data-part=call-feature]')?.options && [..."+form+".querySelector('[data-part=call-feature]').options].some(x=>x.value==="+J(function)+")"));
                await p.Fill(Inside(form+".querySelector('[data-part=call-feature]')"),function);
                await p.Click(Inside(Page.State(caller,field)+".save"));
                await p.Wait(Inside(Page.State(caller,field)+"?.saved.value?.feature==="+J(function)+"&&!"+Page.State(caller,field)+".pending"));
            }
            await Insert(slot,compute);
            // Use the newly inserted trailing execution edge to invoke a
            // native C# function that reads the imported typed object.
            string graphState="windows.get("+J(caller)+").fields.get('group').saved.graph";
            await p.Wait(Inside(graphState+"?.nodes.some(node=>node.kind==='call'&&node.feature==="+J(compute)+")"));
            string added=(await p.Eval(Inside(graphState+".nodes.find(node=>node.kind==='call'&&node.feature==="+J(compute)+").id"))).S();
            await Insert("insert:"+added+":exit:return",reader);
            await host.PackReply("inspect-reusable-pack project bundle 5","REFUSED");
            await Job(host,p);
            Same(source,original);Same(package,packageBefore);
        }
        var confirmed=Snapshot(store);That(Frames(store).Count==5,"Unexpected project journal shape");
        Directory.Move(source,source+"-offline");Directory.Move(package,package+"-offline");
        await using(var host=await StartHome(config))
        await using(var p=await Open(host))
        {
            await OpenDoc(p,anchor);await p.Wait(Inside(Page.State(anchor,"Count")+".saved.value===8"));
            await OpenDoc(p,graph);await p.Wait(Inside(Page.State(graph,"$graph")+"?.saved.graph.nodes[0].id==='result'"));
            await Job(host,p);
        }
        Same(store,confirmed);Same(source+"-offline",original);Same(package+"-offline",packageBefore);
        Same(producer,producerBytes);Same(producerStore,producerBefore);
        pass("actual edited Home project host-approved typed reusable source/Blueprint/native PNG registration in one confirmed frame, stale/tamper refusal, preserved local draft, reused catalog/call editor and real native Build/Run after original and package offline restart");
    }
}
