using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task EditorExample()
    {
        string root=Path.Combine(tools.Root,"counter example 한글"),otherRoot=Path.Combine(tools.Root,"other example");
        var prepared=await tools.Probe("--prepare-local-editor-example",root);
        var other=await tools.Probe("--prepare-local-editor-example",otherRoot);
        string source=Path.GetDirectoryName(prepared["project"].S())!,store=prepared["store"].S(),otherStore=other["store"].S(),config=prepared["catalog"].S();
        var original=Snapshot(source);var otherOriginal=Snapshot(Path.GetDirectoryName(other["project"].S())!);
        That(prepared["optionalAi"]!.GetValue<bool>()==false&&prepared["initialCount"].I()==3&&!Directory.Exists(store),"Example prepared unexpected state");
        await tools.Refuse("--prepare-local-editor-example",root);Same(source,original);
        // The exact prepared catalog is exercised; append a second
        // independently prepared slot solely for isolation acceptance.
        var catalog=Parse(File.ReadAllText(config));var otherCatalog=Parse(File.ReadAllText(other["catalog"].S()));
        var second=otherCatalog["projects"]![0]!.DeepClone();second["id"]="other";second["label"]="Independent example";
        catalog["projects"]!.AsArray().Add(second);File.WriteAllText(config,catalog.ToJsonString());
        const string obj="Project.CounterStudio::Counter",created="Project.CounterStudio::Note";
        string fixture=Path.Combine(tools.Root,"메모.txt"),secondFile=Path.Combine(tools.Root,"second.txt");
        const string body="Counter Studio 한글\n<script>literal text</script>\n";
        HostTools.WriteFixtureText(fixture,body);HostTools.WriteFixtureText(secondFile,"second copy");
        string oversized=Path.Combine(tools.Root,"oversized.bin");HostTools.WriteFixture(oversized,new byte[512*1024+1]);
        string E(string id)=>"document.querySelector("+J("#"+id)+")";
        string Model(string id)=>"editors.get("+J(id)+")";
        string Inside(string id,string expression)=>"document.querySelector('iframe[data-project='+ "+J(id)+" +']').contentWindow.eval("+J(expression)+")";
        async Task<Page> Owner(HomeHost host)
        {
            var p=await browser.NewPage(host.Url);await p.Fill(E("home-token"),host.Token);await p.Click(E("home-connect"));await p.Wait("!document.querySelector('#catalog').hidden");return p;
        }
        async Task Open(Page p,string id)
        {await p.Click("document.querySelector('#project-list [data-open-project="+id+"]')");await p.Wait(Model(id)+"?.ready===true&&selected==="+J(id));}
        async Task ResourcePane(Page p,string id)
        {await p.Click(E("resource-toggle"));await p.Wait(Model(id)+".resources!==undefined&&"+Model(id)+".resources!==null&&!"+E("resource-panel")+".hidden");}
        async Task<FileInfo> SelectFile(Page p,string id,string path)
        {await p.ChooseFile("#resource-file",path);await p.Wait(Model(id)+".resourceDraft?.file.name==="+J(Path.GetFileName(path)));return new FileInfo(path);}
        async Task SaveAsset(Page p,string id,int revision)
        {await p.Click(E("resource-import"));await p.Wait(Model(id)+".resources?.revision==="+revision+"&&!"+Model(id)+".resourceSending&&"+Model(id)+".resourceDraft===null");}
        string resourceId="",resourceHash="";
        await using(var host=await StartHome(config))
        {
            await using var p=await Owner(host);await Open(p,"counter");
            That((await p.Eval(E("helper-toggle")+".hidden&&homeCatalog.agentConnectionsAvailable===false"))!.GetValue<bool>(),"AI-free example requires AI");
            await ResourcePane(p,"counter");
            That(!File.Exists(Path.Combine(store,"resources.journal"))&&Frames(store).Count==0,"Read-only resource list created storage");
            var guestStatus=await p.Eval(Inside("counter","(async()=> (await fetch('/home/resources?id=counter',{headers:{Authorization:'Bearer '+token}})).status)()"));
            That(guestStatus.I()==401,"Editor credential could access host-owned resource copies");
            var oversizedRequest=await p.Eval("(async()=> (await fetch('/home/resources/import',{method:'POST',headers:{Authorization:'Bearer '+homeToken,'Content-Type':'application/json'},body:'x'.repeat(900*1024)})).status)()");
            That(oversizedRequest.I()==413&&!File.Exists(Path.Combine(store,"resources.journal")),"Resource transport budget did not fail before storage");
            await SelectFile(p,"counter",fixture);
            await p.ChooseFile("#resource-file",oversized);
            await p.Wait(E("resource-status")+".textContent.includes('한도')&&"+Model("counter")+".resourceDraft.file.name==="+J(Path.GetFileName(fixture)));
            That(!File.Exists(Path.Combine(store,"resources.journal")),"File selection implicitly imported");
            // Lose a real successful response; the exact command is retained
            // until an explicit retry, with no duplicate on the server.
            await p.Eval("(()=>{const f=window.fetch;window.fetch=async(path,options)=>{const r=await f(path,options);if(path==='/home/resources/import'&&r.ok){window.fixtureLostImport=JSON.parse(options.body);window.fetch=f;throw Error('fixture lost receipt')}return r}})()");
            await p.Click(E("resource-import"));await p.Wait(Model("counter")+".resourceDraft?.item!=null&&!"+Model("counter")+".resourceSending&&"+E("resource-status")+".textContent.includes('유지')");
            That((await p.Eval(Model("counter")+".resourceDraft.command===fixtureLostImport.command"))!.GetValue<bool>(),"Lost receipt dropped command identity");
            That(File.Exists(Path.Combine(store,"resources.journal"))&&Frames(store).Count==0,"Asset receipt loss affected confirmed declarations");
            await SaveAsset(p,"counter",1);
            That((await p.Eval(Model("counter")+".resources.items.length===1"))!.GetValue<bool>(),"Lost-response retry duplicated resource");
            resourceId=(await p.Eval(Model("counter")+".resources.items[0].id")).S();
            resourceHash=(await p.Eval(Model("counter")+".resources.items[0].hash")).S();
            That((await p.Eval(Model("counter")+".resources.items.every(item=>!('data' in item)&&!('command' in item))"))!.GetValue<bool>(),"Resource list exposed copy bytes or command receipts");
            var bad=await p.Eval("(async()=>{const headers={Authorization:'Bearer '+homeToken,'Content-Type':'application/json'},bad={...fixtureLostImport,revision:1,command:resourceId(),item:{...fixtureLostImport.item,id:resourceId(),hash:'0'.repeat(64)}};return (await fetch('/home/resources/import',{method:'POST',headers,body:JSON.stringify(bad)})).status})()");
            That(bad.I()==409,"Invalid resource hash admitted");
            That(resourceHash==Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(fixture))).ToLowerInvariant(),"Resource hash differs from actual selected file");
            await p.Click("document.querySelector("+J("[data-resource-id=\""+resourceId+"\"]")+")");
            await p.Wait(Model("counter")+".resourceRead?.preview==="+J(body));
            That((await p.Eval(E("resource-preview")+".textContent==="+J(body)+"&&"+E("resource-preview")+".querySelector('script')===null"))!.GetValue<bool>(),"Resource preview rendered executable markup or altered bytes");
            await p.Eval("(()=>{const blob=URL.createObjectURL,click=HTMLAnchorElement.prototype.click;URL.createObjectURL=function(value){value.arrayBuffer().then(async bytes=>window.exampleDownloadedHash=await resourceDigest(bytes));return blob.call(URL,value)};HTMLAnchorElement.prototype.click=function(){if(this.download){window.exampleDownloadedName=this.download;return}return click.call(this)}})()");
            await p.Click(E("resource-download"));await p.Wait("window.exampleDownloadedName==="+J(Path.GetFileName(fixture))+"&&window.exampleDownloadedHash==="+J(resourceHash));
            await p.Fill(E("resource-search"),"missing");That((await p.Eval(E("resource-list")+".children.length===0"))!.GetValue<bool>(),"Search did not filter");
            await p.Fill(E("resource-search"),"메모");That((await p.Eval(E("resource-list")+".children.length===1"))!.GetValue<bool>(),"Unicode search failed");
            await p.Fill(E("resource-search"),"");
            await SelectFile(p,"counter",secondFile);
            await p.Click(E("home-button"));await Open(p,"other");await ResourcePane(p,"other");
            That((await p.Eval(Model("other")+".resources.items.length===0&&!"+Model("other")+".resourceDraft"))!.GetValue<bool>()&&!File.Exists(Path.Combine(otherStore,"resources.journal")),"Resources crossed project boundaries");
            var wrong=await p.Eval("(async()=>{const r=await fetch('/home/resources/read',{method:'POST',headers:{Authorization:'Bearer '+homeToken,'Content-Type':'application/json'},body:"+J(J(new{id="other",resource=resourceId,hash=resourceHash}))+"});return r.status})()");
            That(wrong.I()==409,"Other project read a resource ID");
            await p.Click("document.querySelector('[data-editor=counter]')");await p.Wait(Model("counter")+".resourceDraft?.file.name==='second.txt'");
            // A second actual Home context confirms a distinct import.
            await using(var peer=await Owner(host))
            {
                await Open(peer,"counter");await ResourcePane(peer,"counter");await SelectFile(peer,"counter",secondFile);await SaveAsset(peer,"counter",2);
                await peer.Eval("(()=>{const child=document.querySelector('iframe').contentWindow,credential=child.eval('token'),generation=child.eval('session');window.fixtureReleased=async()=> (await fetch('/project/counter/api/events?after=0',{headers:{Authorization:'Bearer '+credential,'X-Target-Session':generation}})).status})()");
                await peer.Click(E("project-close"));await peer.Wait("!editors.has('counter')");
                That((await peer.Eval("fixtureReleased()")).I()==401,"Peer writer not released before semantic Save");
            }
            var beforeStale=ReadObservedBytes(Path.Combine(store,"resources.journal"));
            var delayedReplay=await p.Eval("(async()=>{const r=await fetch('/home/resources/import',{method:'POST',headers:{Authorization:'Bearer '+homeToken,'Content-Type':'application/json'},body:JSON.stringify(fixtureLostImport)});return r.ok?await r.json():null})()");
            That(delayedReplay?["replayed"]?.GetValue<bool>()==true&&delayedReplay["revision"].I()==2&&beforeStale.AsSpan().SequenceEqual(ReadObservedBytes(Path.Combine(store,"resources.journal"))),"Delayed exact resource replay changed committed bytes");
            await p.Click(E("resource-import"));await p.Wait(Model("counter")+".resourceDraft?.item!=null&&!"+Model("counter")+".resourceSending&&"+E("resource-status")+".textContent.includes('유지')");
            That(beforeStale.AsSpan().SequenceEqual(ReadObservedBytes(Path.Combine(store,"resources.journal"))),"Stale asset request changed bytes");
            await p.Click(E("resource-refresh"));await p.Wait(Model("counter")+".resources.revision===2");
            That((await p.Eval(Model("counter")+".resourceDraft.revision===1"))!.GetValue<bool>(),"Refresh silently rebased resource import");
            await p.Click(E("resource-cancel"));await p.Click(E("resource-close"));
            // Actual semantic editing and creation from this AI-free sample.
            await p.Eval(Inside("counter",Page.OpenAction(obj)));await p.Wait(Inside("counter","windows.has("+J(obj)+")"));
            var field=Page.State(obj,"Count");await p.Wait(Inside("counter",field+".saved.value===3"));
            await p.Fill(Inside("counter",field+".input"),"9");await p.Click(Inside("counter",field+".save"));await p.Wait(Inside("counter",field+".saved.value===9"));
            await p.Click(Inside("counter","document.querySelector('#finder-create')"));
            await p.Click(Inside("counter","document.querySelector('[data-create-field=\"object:new\"]')"));
            await p.Wait(Inside("counter","activePanel!==null&&documents.get(activePanel)?.fields.has('object:new')"));
            string anchor=(await p.Eval(Inside("counter","activePanel"))).S();
            string form=Page.Field(anchor,"object:new");
            foreach(var (selector,value) in new[]{("[data-part=\"schema-name\"]","Noteschema"),("[data-part=\"name\"]","Note"),("[data-field-name=\"0\"]","Count"),("[data-field-value=\"0\"]","11")})
                await p.Fill(Inside("counter",form+".querySelector("+J(selector)+")"),value);
            await p.Click(Inside("counter",Page.State(anchor,"object:new")+".save"));
            try{await p.Wait(Inside("counter","catalogEntries.has("+J(created)+")"));}
            catch(TimeoutException error){
                string state="(()=>{const f="+Page.State(anchor,"object:new")+";return {status:f?.state.textContent,dirty:f?.dirty,pending:!!f?.pending,mode:f?.objectForm?.mode.value,input:f?.input.value,connected}})()";
                throw new InvalidOperationException("Sample create did not confirm: "+(await p.Eval(Inside("counter",state))),error);
            }
            await p.Eval(Inside("counter",Page.OpenAction(created)));await p.Wait(Inside("counter",Page.State(created,"Count")+".saved.value===11"));
            That(Frames(store).Count==2,"Sample data Save produced unexpected revision count");
            await p.Wait(Model("counter")+".info.revision===2");
            // The example runs the confirmed revision, not an unsaved edit.
            await p.Fill(Inside("counter",field+".input"),"99");
            That((await p.Eval(Inside("counter",field+".dirty&&"+field+".saved.value===9")))!.GetValue<bool>(),"Sample draft was implicitly saved");
            await p.Click(E("run"));await p.Wait(Model("counter")+".jobs.some(j=>j.state==='awaiting-approval')",120);
            string job=(await p.Eval(Model("counter")+".jobs.find(j=>j.state==='awaiting-approval').id")).S();
            var review=await host.Review(job);That(host.Results==0,"Sample executed before explicit approval");
            await host.Command("approve "+job+" "+review["approval"].S());
            await p.Wait(Model("counter")+".jobs.some(j=>j.id==="+J(job)+"&&j.state==='completed')",120);
            await p.Wait("jobLogs.get("+J(job)+")?.includes('Counter: 9')");
            That((await p.Eval(Inside("counter",field+".dirty&&"+field+".input.value==='99'&&"+field+".saved.value===9")))!.GetValue<bool>()&&Frames(store).Count==2,"Run consumed or discarded the sample draft");
            await p.Click(Inside("counter",field+".reset"));await p.Wait(Inside("counter","!"+field+".dirty"));
            Same(source,original);
        }
        Directory.Move(source,source+"-offline");
        await using(var host=await StartHome(config))
        {
            await using var p=await Owner(host);await Open(p,"counter");await ResourcePane(p,"counter");
            That((await p.Eval(Model("counter")+".resources.revision===2&&"+Model("counter")+".resources.items.length===2"))!.GetValue<bool>(),"Managed resources not restored");
            await p.Click("document.querySelector("+J("[data-resource-id=\""+resourceId+"\"]")+")");await p.Wait(Model("counter")+".resourceRead?.preview==="+J(body));
            await p.Eval(Inside("counter",Page.OpenAction(obj)));await p.Wait(Inside("counter",Page.State(obj,"Count")+".saved.value===9"));
            await p.Eval(Inside("counter",Page.OpenAction(created)));await p.Wait(Inside("counter",Page.State(created,"Count")+".saved.value===11"));
            Same(source+"-offline",original);Same(Path.GetDirectoryName(other["project"].S())!,otherOriginal);
        }
        string journal=Path.Combine(store,"resources.journal");byte[] corrupted=File.ReadAllBytes(journal);corrupted[^1]^=1;File.WriteAllBytes(journal,corrupted);
        string occupant=Path.Combine(otherStore,"resources.journal");
        if(OperatingSystem.IsLinux())File.CreateSymbolicLink(occupant,Path.Combine(otherStore,"missing-resource"));
        else Directory.CreateDirectory(occupant);
        await using(var host=await StartHome(config))
        {
            await using var p=await Owner(host);await Open(p,"counter");await p.Click(E("resource-toggle"));await p.Wait(E("resource-status")+".textContent.length>0&&"+Model("counter")+".resources===null");
            That(corrupted.AsSpan().SequenceEqual(File.ReadAllBytes(journal)),"Corrupt resource journal overwritten");
            await p.Click(E("home-button"));await Open(p,"other");await p.Click(E("resource-toggle"));
            await p.Wait(E("resource-status")+".textContent.length>0&&"+Model("other")+".resources===null");
            That(OperatingSystem.IsLinux()?new FileInfo(occupant).LinkTarget is not null:Directory.Exists(occupant),"Invalid resource occupant replaced");
            Same(source+"-offline",original);Same(Path.GetDirectoryName(other["project"].S())!,otherOriginal);
        }
        pass("self-contained AI-free native Counter Studio example, explicit file-copy browser import/preview, exact response loss and stale guards, project/owner isolation, actual creation/data Save/approved Build/Run, resource and declaration restart, corrupt copy refusal and original bytes unchanged");
    }
}
