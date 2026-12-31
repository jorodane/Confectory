using static Check;

sealed partial class Scenarios
{
    public async Task ProjectReferences()
    {
        string root=Path.Combine(tools.Root,"reference-art"),store=root+"-store",other=root+"-other",locked=root+"-locked",config=root+".json";
        Write(tools.Root,Path.GetFileName(config),J(new{projects=new object[]{
            new{id="art",label="Art",root,store,templateName="Art"},
            new{id="other",label="Other",root=other,store=other+"-store",templateName="Other"},
            new{id="locked",label="Locked",root=locked,store=locked+"-store",templateName="Locked",collaborationOwnerHash=new string('1',64)}}}));
        string FileAt(string folder,byte[] value){
            var dir=Directory.CreateDirectory(Path.Combine(tools.Root,folder));
            var path=Path.Combine(dir.FullName,"same.png");HostTools.WriteFixture(path,value);return path;
        }
        var red=FileAt("red",PicturePng(255,0,0));var blue=FileAt("blue",PicturePng(0,0,255));
        var bad=FileAt("bad",[1,2,3]);
        string E(string id)=>"document.getElementById("+J(id)+")";
        string Q(string selector)=>"document.querySelector("+J(selector)+")";
        string Row(string id)=>Q("[data-reference-id='"+id+"']");
        const string model="editors.get('art')",api="/home/resources/references",list="document.querySelectorAll('[data-reference-id]')";
        var ledger=Path.Combine(store,"project-references.journal");
        async Task<Page> Login(HomeHost host){
            var p=await browser.NewPage(host.Url);
            await p.Fill(E("home-token"),host.Token);await p.Click(E("home-connect"));await p.Wait("!"+E("catalog")+".hidden");
            await p.Eval("window.probePosts=[];const oldFetch=window.fetch;window.fetch=(path,options)=>{if(options?.method==='POST')probePosts.push(path);return oldFetch(path,options)};void 0");
            return p;
        }
        async Task Open(Page p,string id="art"){
            await p.Click(Q("#project-list [data-open-project="+id+"]"));await p.Wait("editors.get("+J(id)+")?.ready");
        }
        async Task Settings(Page p,int revision){
            await p.Click(E("settings-toggle"));await p.Click(E("settings-images"));await Loaded(p,revision);
        }
        Task Loaded(Page p,int revision)=>p.Wait(E("reference-status")+".textContent.includes('목록 r"+revision+" ')");
        async Task Pixel(Page p,bool first){
            var img=E("reference-image");
            await p.Wait("!"+img+".hidden&&"+img+".complete&&"+img+".naturalWidth===2");
            That((await p.Eval("(()=>{const c=document.createElement('canvas').getContext('2d');c.drawImage("+img+",0,0);return c.getImageData(0,0,1,1).data["+(first?0:2)+"]===255})()"))!.GetValue<bool>(),"Wrong same-name PNG pixels");
        }
        async Task Choose(Page p,string file,bool first){
            await p.ChooseFile("#reference-file",file);await Pixel(p,first);await p.Wait("!"+E("reference-accept")+".disabled");
        }
        string firstId,secondId,gameId;byte[] game;
        await using(var host=await StartHome(config))
        await using(var p=await Login(host))
        await using(var q=await Login(host))
        {
            var create=Q("#project-list [data-reference-create=art]");
            That((await p.Eval("!"+Q("[data-reference-create=locked]")))!.GetValue<bool>(),"Locked owner could create");
            That((await p.Eval("fetch('"+api+"/import',{method:'POST',body:'{}'}).then(r=>r.status)")).I()==401,"Unauthenticated import");
            That((await p.Eval("request('/home/open-new',{id:'locked'}).catch(e=>e.status)")).I()==403,"Locked template opened");
            // Bound the observation to the selection, after both deliberate denial probes.
            await p.Eval("probePosts.length=0");
            await p.Click(create);await p.ChooseFile("#reference-file",bad);await p.Wait(E("reference-message")+".textContent.includes('지원하는')");
            await Choose(p,red,true);await p.Click(E("reference-cancel"));
            That(!Directory.Exists(root)&&!Directory.Exists(store)&&(await p.Eval("!probePosts.includes('/home/open-new')&&!probePosts.includes('"+api+"/import')"))!.GetValue<bool>(),"Preview created or posted a copy");
            await p.Click(create);await Choose(p,red,true);await p.Click(E("reference-accept"));await p.Wait(model+"?.ready===true");
            await Settings(p,1);
            Console.WriteLine("REF create r1 after local preview/cancel");
            firstId=(await p.Eval(list+"[0].dataset.referenceId")).S();
            await q.Click(create);await Choose(q,blue,false);await q.Click(E("reference-accept"));
            await q.Wait(E("reference-message")+".textContent.includes('권한')");
            That((await q.Eval("!probePosts.includes('"+api+"/import')"))!.GetValue<bool>(),"Stale template uploaded PNG to existing project");
            await q.Click(E("reference-cancel"));await Open(q);await Settings(q,1);
            await q.Click(Row(firstId)+".lastElementChild");await Pixel(q,true);
            Console.WriteLine("REF stale create refused, second Home reviewing first PNG");
            await p.Click(E("settings-toggle"));await p.Click(E("resource-toggle"));await p.Wait(model+".resources?.revision===0");
            await p.ChooseFile("#resource-file",red);await p.Wait(model+".resourceDraft!=null");
            gameId=(await p.Eval(model+".resourceDraft.id")).S();await p.Click(E("resource-import"));await p.Wait(model+".resources.revision===1&&!"+model+".resourceDraft");
            game=ReadObservedBytes(Path.Combine(store,"resources.journal"));
            await p.ChooseFile("#resource-file",blue);await p.Wait(model+".resourceDraft!=null");
            var draft=(await p.Eval(model+".resourceDraft.id")).S();
            await p.Click(E("resource-toggle"));await Settings(p,1);
            await p.Fill(E("linked-search"),"retain search");
            var before=ReadObservedBytes(ledger);
            await p.Click(E("reference-add"));await Choose(p,blue,false);await p.Click(E("reference-cancel"));
            That(before.SequenceEqual(ReadObservedBytes(ledger))&&(await p.Eval("probePosts.filter(x=>x==='"+api+"/import').length===1"))!.GetValue<bool>(),"Cancelled file was transmitted");
            await p.Click(E("reference-add"));await Choose(p,blue,false);await p.Click(E("reference-accept"));await Loaded(p,2);
            Console.WriteLine("REF same name r2 with unrelated draft");
            secondId=(await p.Eval("[..."+list+"].find(r=>r.dataset.referenceId!=="+J(firstId)+").dataset.referenceId")).S();
            That(firstId!=secondId&&firstId!=gameId&&(await p.Eval(list+".length===2&&"+model+".resourceDraft.id==="+J(draft)+"&&"+E("linked-search")+".value==='retain search'"))!.GetValue<bool>(),"Draft collision");
            before=ReadObservedBytes(ledger);
            await q.Click(E("reference-accept"));await q.Wait(E("reference-message")+".textContent.includes('권한')");
            await q.Click(E("reference-cancel"));
            var malformed="(async()=>{const b=new Uint8Array([1,2,3]);return request('"+api+"/import',{id:'art',revision:2,command:resourceId(),item:{name:'same.png',type:'image/png',id:resourceId(),size:3,hash:await resourceDigest(b),modifiedAt:1,data:resourceEncode(b)}}).catch(e=>e.status)})()";
            That((await p.Eval(malformed)).I()==409&&before.SequenceEqual(ReadObservedBytes(ledger)),"Invalid PNG or stale removal accepted");
            await p.Click(Row(secondId)+".firstElementChild");await Pixel(p,false);await p.Click(E("reference-cancel"));
            await p.Click(Row(firstId)+".lastElementChild");await Pixel(p,true);await p.Click(E("reference-cancel"));
            That(before.SequenceEqual(ReadObservedBytes(ledger)),"View/removal cancel changed references");
            await p.Click(Row(firstId)+".lastElementChild");await Pixel(p,true);await p.Click(E("reference-accept"));await Loaded(p,3);
            That((await p.Eval("!"+Row(firstId)+"&&!!"+Row(secondId)+"&&"+model+".resourceDraft.id==="+J(draft)))!.GetValue<bool>(),"Wrong removal");
            await p.Click(E("settings-toggle"));await p.Click(E("resource-toggle"));await p.Click(E("resource-cancel"));
            Console.WriteLine("REF stale remove and malformed PNG refused, retire r3");
            await q.Click(E("project-hide"));await Open(q,"other");await Settings(q,0);
            That((await q.Eval(list+".length===0"))!.GetValue<bool>()&&!File.Exists(Path.Combine(other+"-store","project-references.journal")),"Cross-project leak or journal created on read");
            That(host.Results==0&&Frames(store).Count==0,"Reference action saved declarations or started a job");
        }
        await using(var host=await StartHome(config))
        await using(var p=await Login(host)){
            await Open(p);await Settings(p,3);
            await p.Click(Q("[data-restore-reference='"+firstId+"']"));await p.Click(E("reference-accept"));await Loaded(p,4);
            await p.Click(Row(firstId)+".firstElementChild");await Pixel(p,true);await p.Click(E("reference-cancel"));
        }
        await using(var host=await StartHome(config))
        await using(var p=await Login(host)){
            await Open(p);await Settings(p,4);
            Console.WriteLine("REF second restart r4 after exact retirement Undo");
            await p.Click(Row(secondId)+".firstElementChild");await Pixel(p,false);await p.Click(E("reference-cancel"));
            That((await p.Eval(list+".length===2&&!!"+Row(firstId)+"&&!"+Q("[data-restore-reference]")) )!.GetValue<bool>()&&
                game.SequenceEqual(ReadObservedBytes(Path.Combine(store,"resources.journal")))&&Frames(store).Count==0&&host.Results==0&&
                File.ReadAllBytes(red).SequenceEqual(PicturePng(255,0,0))&&File.ReadAllBytes(blue).SequenceEqual(PicturePng(0,0,255)),"Reference replay changed source, unrelated asset or declarations");
        }
        pass("Home project PNG references: local preview/cancel, new template + same-name registration, owner, malformed PNG and stale writes, independent game asset/draft, retire and undo across two restarts");
    }
}
