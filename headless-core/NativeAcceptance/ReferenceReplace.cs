using System.Security.Cryptography;
using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task ReferenceReplace()
    {
        const string ns="Sample.Screens::",model="editors.get('screens')",modal="#reference-uses ";
        string source=Path.Combine(tools.Root,"replace-source"),store=source+"-store",config=source+".json";
        var sample=CopyWidgetProject(source);
        var original=Snapshot(source);
        var (approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{projects=new[]{new{id="screens",label="Binding",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash=hash}}}));
        string In(string expr)=>"document.querySelector('iframe[data-project=screens]').contentWindow.eval("+J(expr)+")";
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string E(string css)=>In(Q(css));
        string F(string name,string field)=>"documents.get("+J(ns+name)+")?.fields.get("+J(field)+")";
        string Slot(string name,string field)=>E($"[data-layout-properties='{ns+name}'] [data-layout-field='{field}']");
        string Location(string name,string selector)=>E(modal+"[data-consumer='"+ns+name+"'] "+selector);
        string Choice(string id)=>E(modal+"option[value='"+id+"']");
        async Task<Page> Open(HomeHost host)
        {
            await host.ParticipantReply("owner screens "+secret,true);
            var p=await browser.NewPage(host.Url);await p.Viewport(2048,1080);
            await p.Fill(Q("#home-token"),host.Token);await p.Click(Q("#home-connect"));await p.Wait("!document.querySelector('#catalog').hidden");
            await p.Click(Q("[data-open-project=screens]"));await p.Wait(model+"?.ready===true");
            if((await p.Eval(E("#finder")+".hidden"))!.GetValue<bool>())await p.Click(E("#finder-toggle"));
            return p;
        }
        async Task Find(Page p,string name,bool select=false)
        {
            await p.Fill(E("#catalog-search"),name);
            await p.Click(E("[data-"+(select?"select":"browse")+"-id='"+ns+name+"']"));
        }
        async Task Definition(Page p,string name)
        {
            // Visual search opens the crop. Definition references live on the ordinary object document.
            await p.Click(E("#finder-areas [data-area='']"));
            await Find(p,name);await p.Click(In("windows.get("+J(ns+name)+")?.menu"));
            await p.Click(E("[data-reference-owner='"+ns+name+"']"));
        }
        async Task Asset(Page p,string id)
        {
            await p.Click(Q("#resource-toggle"));await p.Wait(model+".resources!=null");
            await p.Click(Q("[data-resource-id='"+id+"']"));await p.Wait(model+".resourceRead?.item.id==="+J(id));
            await p.Click(Q("#resource-uses"));
        }
        async Task Revision(Page p,int revision)
        {
            await p.Wait(model+".info.revision==="+revision+"&&"+In("!tableGroup"));
            That(Frames(store).Count==revision,"Replacement split across revisions");
        }
        async Task Save(Page p,string id,int revision)
        {
            await p.Fill(E(modal+"select"),id);
            await p.Click(E(modal+"[data-save]"));await p.Wait("!"+E(modal+"[data-undo]")+".hidden");
            await Revision(p,revision);
        }
        async Task Undo(Page p,int revision)
        {
            await p.Click(E(modal+"[data-undo]"));await p.Wait(E(modal+"[data-undo]")+".hidden");
            await Revision(p,revision);
        }
        string first="",second="",after="";
        await using(var host=await StartHome(config))
        await using(var p=await Open(host))
        {
            try{
            await p.Click(Q("#resource-toggle"));await p.Wait(model+".resources?.revision===0");
            await p.Fill(Q("#resource-layout-name"),"Variants");await p.Click(Q("#resource-new-folder"));await p.Click(Q("#resource-layout-confirm"));
            await p.Wait(model+".resources.revision===1&&!"+model+".resourceSending");
            string folder=(await p.Eval(model+".resources.folders[0].id")).S();
            async Task<(string Id,string Ref)> Import(string name,byte[] bytes,int revision,string parent="")
            {
                string dir=Path.Combine(tools.Root,"incoming"+revision);Directory.CreateDirectory(dir);
                var path=Path.Combine(dir,name);HostTools.WriteFixture(path,bytes);
                await p.Fill(Q("#resource-folder"),parent);
                await p.ChooseFile("#resource-file",path);await p.Wait(model+".resourceDraft!=null");
                var id=(await p.Eval(model+".resourceDraft.id")).S();
                await p.Click(Q("#resource-import"));await p.Wait(model+".resources.revision==="+revision+"&&!"+model+".resourceSending");
                return(id,J(new{id,hash=Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant()}));
            }
            (second,after)=await Import("Atlas.png",EncodePng(32,16,2,new byte[16*97]),2,folder);
            var small=await Import("Tiny.png",PicturePng(0,0,255),3);
            var wave=await Import("Bell.wav",File.ReadAllBytes(Path.Combine(sample,"sounds","bell.wav")),4);
            var knock=await Import("Knock.wav",File.ReadAllBytes(Path.Combine(sample,"sounds","knock.wav")),5);
            (first,string before)=await Import("Atlas.png",SpriteAtlas(),6);
            await p.Click(Q("#resource-close"));
            await Find(p,"Start",true);await Find(p,"Back",true);await Find(p,"Primary",true);await Find(p,"Secondary",true);
            await p.Click(E("#layout-open"));await p.Wait(In("!layoutState.loading&&layoutState.sprites.length===2"));
            foreach(var name in new[]{"SpriteA","SpriteB"}){
                await p.Click(E($"[data-layout-select='{ns+name}']"));
                await p.Fill(Slot(name,"SourceImage"),before);await p.Wait(Slot(name,"Width")+".value==='32'");
            }
            foreach(var name in new[]{"Start","Back"})await PickWidgetSource(p,Slot(name,"Image"),"sprite:"+ns+"SpriteA");
            foreach(var name in new[]{"Primary","Secondary"})await PickWidgetSource(p,Slot(name,"Sound"),wave.Ref);
            await p.Wait("!"+Slot("Secondary","PitchSemitones")+".disabled");
            await p.Fill(Slot("Secondary","PitchSemitones"),"-3.5");
            await p.Fill(Slot("Secondary","PlaybackRate"),"1.25");
            string Effect(string plain)=>plain[..^1]+",\"playbackRate\":1.25,\"pitchSemitones\":-3.5}";
            await p.Click(E("#layout-save"));await Revision(p,1);
            await p.Wait(Slot("SpriteA","SourceImage")+".disabled&&"+Slot("SpriteB","SourceImage")+".disabled");
            string direct="(async()=>{const f="+F("SpriteB","SourceImage")+",t=target(f,f.saved.version),r=await call('/api/propose',t);try{await call('/api/submit',{...t,proposal:r.proposal,value:"+J(after)+"});return false}catch(e){return e.message.includes('고정')}})()";
            That((await p.Eval(In(direct)))!.GetValue<bool>()&&Frames(store).Count==1,"Direct legacy reassignment escaped");
            await p.Fill(Slot("SpriteB","Width"),"29");
            await p.Click(E("#layout-close"));
            var invitation=await host.ParticipantReply("invite screens Reader viewer",true);
            await using var guest=await browser.NewPage(host.Url+"project/screens/");
            await guest.Fill(Q("#token"),invitation["invitation"].S());await guest.Click(Q("#join"));await guest.Wait("connected&&!canWrite");
            That(await Api(guest,"/project/screens/api/reference-uses?kind=picture&source="+first)==403,"Viewer saw host resource paths");
            await Asset(p,first);await p.Wait(Choice(second));
            That((await p.Eval(E(modal+"strong")+".textContent.startsWith('Project / Atlas.png')&&"+Choice(second)+".textContent.includes('Variants / Atlas.png')&&!"+Choice(small.Id)+"&&!"+Choice(wave.Id)))!.GetValue<bool>(),"Identity, type or crop mismatch");
            await p.Fill(E(modal+"select"),second);await p.Click(E(modal+"[data-save]"));
            await p.Wait(E(modal+"[role=status]")+".textContent.includes('초안 보존')");
            string a=F("SpriteA","SourceImage"),b=F("SpriteB","SourceImage");
            That((await p.Eval(In("!"+a+".dirty&&!"+b+".dirty&&"+F("SpriteB","Width")+".dirty&&"+F("SpriteB","Width")+".input.value==='29'")))!.GetValue<bool>()&&Frames(store).Count==1,"Partial draft or confirmed edit");
            await p.Click(E(modal+"[data-cancel]"));
            await BrowseSprite(p,E,"SpriteB");
            await p.Fill(Slot("SpriteB","Width"),"32");await p.Wait(In("!"+F("SpriteB","Width")+".dirty"));await p.Click(E("#layout-close"));
            await Asset(p,first);await p.Wait(Choice(second));
            await p.Fill(E(modal+"input[type=search]"),"Variants");await p.Fill(E(modal+"select"),second);
            await p.Click(E(modal+"[data-cancel]"));
            That((await p.Eval(In("!"+a+".dirty&&!"+b+".dirty")))!.GetValue<bool>()&&Frames(store).Count==1,"Cancel mutated fields");
            await p.Eval(In("window.operations=[];const send=window.fetch;window.fetch=(path,o)=>{if(o?.method==='POST')operations.push({path,body:JSON.parse(o.body)});return send(path,o)}"));
            await Asset(p,first);await p.Wait(Choice(second));await Save(p,second,2);
            await p.Wait(In(a+".saved.value==="+J(after)+"&&"+b+".saved.value==="+J(after)));
            await Undo(p,3);await p.Wait(In(a+".saved.value==="+J(before)+"&&"+b+".saved.value==="+J(before)));
            await p.Click(Location("SpriteB","button"));await p.Wait(In("document.activeElement==="+b+".input"));
            await Definition(p,"SpriteA");await p.Wait(Choice(ns+"SpriteB"));await Save(p,ns+"SpriteB",4);
            string start=F("Start","Image"),back=F("Back","Image");
            await p.Wait(In(start+".saved.value==="+J("sprite:"+ns+"SpriteB")+"&&"+back+".saved.value==="+start+".saved.value"));
            await Undo(p,5);await p.Click(Location("Back","button"));await p.Wait(In("document.activeElement==="+back+".input"));
            await Definition(p,"Left");await p.Wait(Choice(ns+"Right"));
            That((await p.Eval("!"+Choice(ns+"Start")+"&&!"+Choice(ns+"SpriteA")))!.GetValue<bool>(),"Non-panel offered for Panel");
            await Save(p,ns+"Right",6);await p.Wait(In(F("Start","Panel")+".saved.value.$ref==="+J(ns+"Right")));
            await Undo(p,7);await p.Wait(In(F("Start","Panel")+".saved.value.$ref==="+J(ns+"Left")));
            await p.Click(E(modal+"[data-cancel]"));
            await Asset(p,wave.Id);await p.Wait(Choice(knock.Id));
            That((await p.Eval("!"+Choice(first)))!.GetValue<bool>(),"Image offered as WAV");
            await Save(p,knock.Id,8);await p.Wait(In(F("Primary","Sound")+".saved.value==="+J(knock.Ref)));
            await p.Wait(In(F("Secondary","Sound")+".saved.value==="+J(Effect(knock.Ref))));
            await Undo(p,9);await p.Wait(In(F("Secondary","Sound")+".saved.value==="+J(Effect(wave.Ref))));
            await p.Click(E(modal+"[data-cancel]"));
            await Asset(p,first);await p.Wait(Choice(second));await Save(p,second,10);
            await p.Click(Location("SpriteA","button"));await p.Wait(In("document.activeElement==="+a+".input"));
            That((await p.Eval(In("operations.filter(r=>r.path.endsWith('/api/propose')).length===9&&operations.filter(r=>r.path.endsWith('/api/propose')&&r.body.saveGroup).length===7&&operations.filter(r=>r.path.endsWith('/api/propose')&&r.body.saveGroup).every(r=>r.body.saveGroup.length===2&&r.body.saveGroup.every(t=>Object.keys(t).every(k=>['id','field','version'].includes(k))))")))!.GetValue<bool>(),"Expected 9 target-only negotiations");
            That(host.Results==0,"Unexpected Build");
            }catch{
                Console.WriteLine("Location diagnostics "+await p.Eval(In("JSON.stringify({status:$('reference-uses')?.innerText,layout:$('layout-status').textContent,selected:[...finderSelection],session:connected})")));throw;
            }
        }
        await using(var host=await StartHome(config))
        await using(var p=await Open(host))
        {
            await Asset(p,first);await p.Wait(E(modal+"[role=status]")+".textContent.includes('없습니다')");
            await p.Click(E(modal+"[data-cancel]"));
            await p.Click(Q("#resource-toggle"));await p.Click(Q("[data-resource-folder-id='"+(await p.Eval(model+".resources.folders[0].id")).S()+"']"));
            await p.Click(Q("#resource-folder-open"));await p.Click(Q("[data-resource-id='"+second+"']"));await p.Click(Q("#resource-uses"));
            await p.Wait(Location("SpriteA","button")+"&&"+Location("SpriteB","button"));
            await p.Click(Location("SpriteB","button"));
            await p.Wait(In(F("SpriteB","SourceImage")+".saved.value==="+J(after)));
            await Definition(p,"SpriteA");await p.Wait(Location("Back","button")+"&&"+Location("Start","button"));
            await Revision(p,10);
            await p.Click(E(modal+"[data-cancel]"));
            await p.Click(Q("#resource-toggle"));await p.Click(Q("[data-resource-id='"+second+"']"));await p.Click(Q("#resource-uses"));
            await p.Wait(Choice(first));await p.Click(Location("SpriteA","input"));
            await Save(p,first,11);
            await p.Wait(In(F("SpriteA","SourceImage")+".saved.value==="+J(after)+"&&"+F("SpriteB","SourceImage")+".saved.value!=="+J(after)));
            await Undo(p,12);
            await p.Wait(In(F("SpriteB","SourceImage")+".saved.value==="+J(after)));
            That((await p.Eval(model+".resources.revision")).I()==6,"Replacement changed the shared resource ledger");
            Console.WriteLine("r1 first use, ordinary reassignment rejected. Closed crop retained. r2/3 group swap/inverse, r10 reboot, r11 isolated SpriteB swap and r12 inverse. Resources still r6.");
            Same(source,original);
        }
        pass("Home · direct PNG, WAV, Sprite and typed Panel uses, same-name folders, type/crop, viewer, clean cancellation and dirty refusal, single and two-slot Save/Undo, exact jump and restart");
    }
}
